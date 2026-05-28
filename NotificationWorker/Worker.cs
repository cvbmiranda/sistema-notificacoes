using System.Text;
using System.Text.Json;
using NotificationWorker.Data;
using NotificationWorker.Models;
using Polly; // Ferramenta de resiliência
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace NotificationWorker;

public class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly IServiceScopeFactory _scopeFactory;

    public Worker(ILogger<Worker> logger, IServiceScopeFactory scopeFactory)
    {
        _logger = logger;
        _scopeFactory = scopeFactory;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {

        var retries = 0;
        while (retries < 5)
        {
            try {
            // Tenta um teste rápido de conexão aqui se quiser, ou apenas siga em frente
                break; 
            } catch {
                retries++;
                _logger.LogWarning("⚠️ RabbitMQ ainda não acordou. Esperando 5s...");
                await Task.Delay(5000);
            }
        }
        var factory = new ConnectionFactory 
        { 
            HostName = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost", 
            UserName = "admin", 
            Password = "adminpassword" 
        };
        using var connection = await factory.CreateConnectionAsync();
        using var channel = await connection.CreateChannelAsync();

        // 1. Configurar a Exchange e a Fila da DLQ 
        await channel.ExchangeDeclareAsync("dlx_notifications", ExchangeType.Direct);
        await channel.QueueDeclareAsync("notifications_dlq", durable: true, exclusive: false, autoDelete: false);
        await channel.QueueBindAsync("notifications_dlq", "dlx_notifications", routingKey: "");

        // 2. Configurar a Fila Principal dizendo: "Se der erro, mande para a dlx_notifications"
        var args = new Dictionary<string, object?>
        {
            { "x-max-priority", 10 },
            { "x-dead-letter-exchange", "dlx_notifications" }
        };
        await channel.QueueDeclareAsync(queue: "notifications_queue", durable: true, exclusive: false, autoDelete: false, arguments: args);

        // 3. Criar a política de Retry com Polly (Tenta 3 vezes, com 2 segundos de pausa)
        var retryPolicy = Policy
            .Handle<Exception>()
            .WaitAndRetryAsync(3, retryAttempt => TimeSpan.FromSeconds(2),
                (exception, timeSpan, retryCount, context) =>
                {
                    _logger.LogWarning("Falha de rede/API. Tentativa {RetryCount} de 3...", retryCount);
                });

        _logger.LogInformation("Worker blindado iniciado. Aguardando mensagens...");

        var consumer = new AsyncEventingBasicConsumer(channel);

        consumer.ReceivedAsync += async (model, ea) =>
        {
            var body = ea.Body.ToArray();
            var message = Encoding.UTF8.GetString(body);
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            var notificationData = JsonSerializer.Deserialize<Notification>(message, options);

            _logger.LogInformation("Processando ID: {Id}", notificationData?.Id);

            try
            {
                // 4. Tenta executar o bloco abaixo sob a proteção do Polly
                await retryPolicy.ExecuteAsync(async () =>
                {
                    await Task.Delay(1000, stoppingToken); // Simula o processamento

                    // SIMULADOR DE FALHA PARA TESTES
                    if (notificationData != null && notificationData.Message.ToLower().Contains("erro"))
                    {
                        throw new Exception("Simulação de falha no servidor de e-mail!");
                    }

                    _logger.LogInformation("E-mail enviado com sucesso!");
                });

                // Se sobreviveu ao retry, atualiza para "sent" e tira da fila principal
                await AtualizarStatusBanco(notificationData?.Id, "sent");
                await channel.BasicAckAsync(deliveryTag: ea.DeliveryTag, multiple: false);
            }
            catch (Exception)
            {
                // 5. Se tentou 3 vezes e todas falharam, cai aqui!
                _logger.LogError("Falha definitiva após 3 tentativas. Movendo para a DLQ...");

                // Atualiza o banco para "failed"
                await AtualizarStatusBanco(notificationData?.Id, "failed");

                // O 'requeue: false' com 'BasicNack' faz o RabbitMQ chutar a mensagem para a DLQ
                await channel.BasicNackAsync(deliveryTag: ea.DeliveryTag, multiple: false, requeue: false);
            }
        };

        await channel.BasicConsumeAsync(queue: "notifications_queue", autoAck: false, consumer: consumer);

        while (!stoppingToken.IsCancellationRequested)
        {
            await Task.Delay(1000, stoppingToken);
        }
    }

    // Método extraído para manter o código limpo
    private async Task AtualizarStatusBanco(Guid? id, string status)
    {
        if (id == null) return;
        using var scope = _scopeFactory.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var notification = await dbContext.Notifications.FindAsync(id);
        
        if (notification != null)
        {
            notification.Status = status;
            await dbContext.SaveChangesAsync();
        }
    }
}