using EquipmentBorrowing.Application.Interfaces;
using EquipmentBorrowing.Application.Services;
using EquipmentBorrowing.Infrastructure.Persistence;
using EquipmentBorrowing.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// 1. Configure PostgreSQL Connection
var connectionString = Environment.GetEnvironmentVariable("EQUIPMENT_BORROWING_DB_CONN")
    ?? builder.Configuration.GetConnectionString("DefaultConnection")
    ?? EquipmentBorrowingDbContext.DefaultConnectionString;

builder.Services.AddDbContext<EquipmentBorrowingDbContext>(options =>
    options.UseNpgsql(connectionString));

// 2. Register Repositories and Unit of Work
builder.Services.AddScoped<IStudentRepository, EfStudentRepository>();
builder.Services.AddScoped<IEquipmentRepository, EfEquipmentRepository>();
builder.Services.AddScoped<IBorrowingRepository, EfBorrowingRepository>();

// 3. Register Application Domain Services
builder.Services.AddScoped<StudentService>();
builder.Services.AddScoped<EquipmentService>();
builder.Services.AddScoped<BorrowEquipmentService>();
builder.Services.AddScoped<ReturnEquipmentService>();
builder.Services.AddScoped<BorrowingHistoryService>();

// 4. Register Controllers & OpenAPI/Swagger
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);

var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<EquipmentBorrowingDbContext>();
    db.Database.Migrate();
}

// 5. Configure HTTP request pipeline
app.UseSwagger();
app.UseSwaggerUI();

app.UseAuthorization();
app.MapControllers();

app.Run();
public partial class Program { }