using System.Text;
using System.Text.Json;
using ApiGateway.Models;
using RabbitMQ.Client;

namespace ApiGateway.Services;

public class RabbitMqService : IMessageBusService
{
    private readonly string _hostname = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";
    private readonly string _queueName = "notifications_queue";

    public async Task PublishNotificationAsync(Notification notification)
    {
        var factory = new ConnectionFactory { HostName = _hostname, UserName = "admin", Password = "adminpassword" };
        using var connection = await factory.CreateConnectionAsync();
        using var channel = await connection.CreateChannelAsync();

        // 1. Configuração exata para bater com a do Worker!
        var args = new Dictionary<string, object?> 
        { 
            { "x-max-priority", 10 },
            { "x-dead-letter-exchange", "dlx_notifications" } // <-- Configuração para Dead Letter Exchange
        };
        await channel.QueueDeclareAsync(queue: _queueName, durable: true, exclusive: false, autoDelete: false, arguments: args);

        byte priorityLevel = notification.Priority.ToLower() switch
        {
            "high" => 10,
            "medium" => 5,
            "low" => 1,
            _ => 1
        };

        var properties = new BasicProperties
        {
            Persistent = true,
            Priority = priorityLevel
        };

        var message = JsonSerializer.Serialize(notification);
        var body = Encoding.UTF8.GetBytes(message);

        await channel.BasicPublishAsync(exchange: string.Empty, routingKey: _queueName, mandatory: false, basicProperties: properties, body: body);
    }
}