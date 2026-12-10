using Microsoft.EntityFrameworkCore;
using OrderManagementAPI.DAL;
using OrderManagementAPI.Middlewares;
using OrderManagementAPI.Services;
using Serilog;
using Swashbuckle.AspNetCore.Swagger;

namespace OrderManagementAPI
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            builder.Host.UseSerilog((context, loggerConfiguration) => loggerConfiguration
                .ReadFrom.Configuration(context.Configuration)
                .Enrich.FromLogContext());
            // Add controller support and configure JSON serialization
            builder.Services.AddControllers()
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.PropertyNamingPolicy = null;
            });
            // Enable Swagger for API documentation
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen();
            // Register DbContext using SQL Server provider
            builder.Services.AddDbContext<OrderManagementDbContext>(options =>
            options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));
            // Allow services to access HttpContext (used for CorrelationId, etc.)
            builder.Services.AddHttpContextAccessor();
            // Register application services
            builder.Services.AddScoped<IOrderService, OrderService>();
            builder.Services.AddSingleton<ICorrelationIdAccessor, CorrelationIdAccessor>();
            // Build the Application
            var app = builder.Build();
            app.UseSerilogRequestLogging();
            // Middleware Pipeline Configuration
            // Enable Swagger UI (only in Development environment)
            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }
            // Enforce HTTPS for all requests
            app.UseHttpsRedirection();
            // Attach a Correlation ID to each request for tracing
            app.UseCorrelationId();
            // Handle Authorization if enabled
            app.UseAuthorization();
            // Map controller endpoints to routes
            app.MapControllers();
            // Start the application
            app.Run();
        }
    }
}
