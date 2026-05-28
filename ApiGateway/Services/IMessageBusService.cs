using ApiGateway.Models;

namespace ApiGateway.Services;

// Essa é a "interface" (um contrato) que diz o que nosso serviço faz
public interface IMessageBusService
{
    Task PublishNotificationAsync(Notification notification);
}