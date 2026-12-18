using BookingService.Data;
using Microsoft.EntityFrameworkCore;
using BookingService.Services;
using System.Text.Json.Serialization;
using EasyNetQ;
using BookingService.Messaging;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(
            new JsonStringEnumConverter());
    });

builder.Services.AddScoped<ReservationService>();
builder.Services.AddOpenApi();

builder.Services.AddDbContext<BookingDbContext>(options =>
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("BookingDb")));

builder.Services.AddSingleton<IBus>(_ =>
    RabbitHutch.CreateBus(
        builder.Configuration.GetConnectionString("RabbitMQ")!));

builder.Services.AddScoped<ReservationSagaOrchestrator>();

builder.Services.AddHostedService<PaymentEventSubscriber>();

builder.Services.AddHostedService<ReservationExpirationWorker>();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider
        .GetRequiredService<BookingDbContext>();

    await db.Database.EnsureCreatedAsync();
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.MapControllers();

app.Run();