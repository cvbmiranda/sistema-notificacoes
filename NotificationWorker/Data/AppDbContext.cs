using Microsoft.EntityFrameworkCore;
using NotificationWorker.Models;

namespace NotificationWorker.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }
    public DbSet<Notification> Notifications { get; set; }
}