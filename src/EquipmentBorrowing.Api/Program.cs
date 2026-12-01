using EquipmentBorrowing.Api.DTOs;
using EquipmentBorrowing.Application.Interfaces;
using EquipmentBorrowing.Application.Services;
using EquipmentBorrowing.Infrastructure.Persistence;
using EquipmentBorrowing.Infrastructure.Repositories;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// 1. Add Controllers with strict Model Validation formatting
builder.Services.AddControllers()
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context.ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => e.ErrorMessage)
                .ToList();

            string message = errors.Count > 0 ? string.Join("; ", errors) : "Invalid request syntax or fields.";
            return new BadRequestObjectResult(new ErrorResponseDto("INVALID_INPUT", message));
        };
    });

// 2. Add Swagger / OpenAPI describing all 16 endpoints
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "Campus Equipment Borrowing API",
        Version = "v1",
        Description = "API-01 through API-16 implementation for ITSD81 Laboratory Activity 5."
    });
});

// 3. PostgreSQL Database Connection (Secret-free via environment variable or user secrets)
string connectionString = Environment.GetEnvironmentVariable("EQUIPMENT_DB_CONNECTION")
    ?? builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Host=localhost;Port=5432;Database=equipment_borrowing;Username=postgres;Password=postgres";

builder.Services.AddDbContext<EquipmentBorrowingDbContext>(options =>
    options.UseNpgsql(connectionString));

// 4. Register TimeProvider, Repositories, and Unit of Work
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IStudentRepository, EfStudentRepository>();
builder.Services.AddScoped<IEquipmentRepository, EfEquipmentRepository>();
builder.Services.AddScoped<IBorrowingRepository, EfBorrowingRepository>();
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

// 5. Register Application Services
builder.Services.AddTransient<BorrowEquipmentService>();
builder.Services.AddTransient<ReturnEquipmentService>();
builder.Services.AddTransient<StudentManagementService>();
builder.Services.AddTransient<EquipmentManagementService>();
builder.Services.AddTransient<CheckOutMultipleEquipmentService>();

// 6. Add CORS to allow Avalonia Desktop and browser clients
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});

var app = builder.Build();

// Enable Swagger UI at /swagger
app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "Equipment Borrowing API v1");
    c.RoutePrefix = "swagger";
});

// Global Safe Error Handling Middleware (Never leak credentials or stack traces)
app.Use(async (context, next) =>
{
    try
    {
        await next();

        // Handle unmapped routes (404) or unsupported methods (405) that didn't hit a controller
        if (context.Response.StatusCode == StatusCodes.Status404NotFound && !context.Response.HasStarted && context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new ErrorResponseDto("NOT_FOUND", "The requested endpoint or resource was not found."));
        }
        else if (context.Response.StatusCode == StatusCodes.Status405MethodNotAllowed && !context.Response.HasStarted && context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new ErrorResponseDto("METHOD_NOT_ALLOWED", "The HTTP method is not supported for this route."));
        }
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Unhandled server error.");
        if (!context.Response.HasStarted)
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/json";
            await context.Response.WriteAsJsonAsync(new ErrorResponseDto("INTERNAL_SERVER_ERROR", "An unexpected server error occurred. Please contact the system administrator."));
        }
    }
});

app.UseCors();
app.MapControllers();

app.Run();

public partial class Program { }
