namespace NotificationWorker.Models;

public class Notification
{
    public Guid Id { get; set; }
    public string Channel { get; set; } = string.Empty;
    public string Recipient { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public string Priority { get; set; } = "low";
    public string Status { get; set; } = "pending";
    public DateTime CreatedAt { get; set; }
}