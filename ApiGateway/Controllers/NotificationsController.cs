using ApiGateway.Data;
using ApiGateway.Models;
using ApiGateway.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ApiGateway.Controllers;

[Authorize]
[ApiController]
[Route("api/[controller]")]
public class NotificationsController : ControllerBase
{
    private readonly AppDbContext _context;
    private readonly IMessageBusService _messageBus;

    // Agora o Controller recebe o Banco E o RabbitMQ
    public NotificationsController(AppDbContext context, IMessageBusService messageBus)
    {
        _context = context;
        _messageBus = messageBus;
    }

    [HttpPost]
    public async Task<IActionResult> CreateNotification([FromBody] Notification request)
    {
        request.Status = "pending";
        request.CreatedAt = DateTime.UtcNow;

        // 1. Salva no Postgres
        _context.Notifications.Add(request);
        await _context.SaveChangesAsync();

        // 2. Envia para a fila do RabbitMQ
        await _messageBus.PublishNotificationAsync(request);

        return AcceptedAtAction(nameof(GetNotification), new { id = request.Id }, request);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetNotification(Guid id)
    {
        var notification = await _context.Notifications.FindAsync(id);
        if (notification == null) return NotFound();
        return Ok(notification);
    }
}