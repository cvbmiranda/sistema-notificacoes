using NotificationWorker;
using NotificationWorker.Data;
using Microsoft.EntityFrameworkCore;

var builder = Host.CreateApplicationBuilder(args);

// Conecta no mesmo banco de dados da API
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql("Host=localhost;Database=NotificationSystemDb;Username=admin;Password=adminpassword"));

builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();