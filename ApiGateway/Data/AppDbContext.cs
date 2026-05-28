using ApiGateway.Models;
using Microsoft.EntityFrameworkCore;

namespace ApiGateway.Data;

public class AppDbContext : DbContext
{
    // O construtor recebe as opções de conexão e passa para a classe base (DbContext)
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    // Isso diz ao EF Core para criar uma tabela chamada "Notifications"
    public DbSet<Notification> Notifications { get; set; }
}