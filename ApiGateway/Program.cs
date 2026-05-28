using System.Text;
using ApiGateway.Data;
using ApiGateway.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using System.IdentityModel.Tokens.Jwt;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();

// 1. Configurando o Swagger para aceitar o (Token JWT)
builder.Services.AddSwaggerGen(c =>
{
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Insira o token JWT desta maneira: Bearer {seu token}"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            new string[] {}
        }
    });
});

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.AddScoped<IMessageBusService, RabbitMqService>();

// 2. CONTRATANDO O SEGURANÇA (Configuração do JWT)
var jwtSettings = builder.Configuration.GetSection("Jwt");
var secretKey = Encoding.ASCII.GetBytes(jwtSettings["Key"]!);

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.RequireHttpsMetadata = false; // Em produção deve ser true
    options.SaveToken = true;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(secretKey),
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidIssuer = jwtSettings["Issuer"],
        ValidAudience = jwtSettings["Audience"]
    };
});

var app = builder.Build();

// --- INÍCIO DA AUTO-MIGRAÇÃO COM RETRY ---
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var retries = 0;
    while (retries < 5)
    {
        try 
        {
            System.Console.WriteLine("Tentando aplicar migrações no banco...");
            db.Database.Migrate(); // Cria as tabelas automaticamente no banco do Docker
            System.Console.WriteLine("Migrações aplicadas com sucesso!");
            break;
        } 
        catch (Exception ex)
        {
            retries++;
            System.Console.WriteLine($"⚠️ Tentativa {retries} de migração falhou. Esperando 5s... Erro: {ex.Message}");
            System.Threading.Thread.Sleep(5000);
        }
    }
}
// --- FIM DA AUTO-MIGRAÇÃO ---

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

// 3. LIGANDO A CATRACA DA PORTA (Autenticação e Autorização)
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// Endpoint para gerar o Token JWT
app.MapGet("/api/auth/token", (IConfiguration config) =>
{
    var jwtSettings = config.GetSection("Jwt");
    var secretKey = Encoding.ASCII.GetBytes(jwtSettings["Key"]!);
    
    var tokenDescriptor = new SecurityTokenDescriptor
    {
        Issuer = jwtSettings["Issuer"],
        Audience = jwtSettings["Audience"],
        Expires = DateTime.UtcNow.AddHours(1), // O token vale por 1 hora
        SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(secretKey), SecurityAlgorithms.HmacSha256Signature)
    };
    
    var tokenHandler = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler();
    var token = tokenHandler.CreateToken(tokenDescriptor);
    
    return Results.Ok(new { token = tokenHandler.WriteToken(token) });
});

app.Run();