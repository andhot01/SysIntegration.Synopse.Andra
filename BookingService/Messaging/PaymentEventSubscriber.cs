using BookingService.Services;
using EasyNetQ;
using Shared.Contracts.Events;

namespace BookingService.Messaging;

public class PaymentEventSubscriber : BackgroundService
{
    private readonly IBus _bus;
    private readonly IServiceScopeFactory _scopeFactory;

    public PaymentEventSubscriber(
        IBus bus,
        IServiceScopeFactory scopeFactory)
    {
        _bus = bus;
        _scopeFactory = scopeFactory;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        using var successSubscription =
            await _bus.PubSub.SubscribeAsync<PaymentSucceededEvent>(
                "booking-service-payment-succeeded",
                async message =>
                {
                    using var scope =
                        _scopeFactory.CreateScope();

                    var orchestrator = scope.ServiceProvider
                        .GetRequiredService<ReservationSagaOrchestrator>();

                    await orchestrator
                        .HandlePaymentSucceededAsync(message);
                });

        using var failureSubscription =
            await _bus.PubSub.SubscribeAsync<PaymentFailedEvent>(
                "booking-service-payment-failed",
                async message =>
                {
                    using var scope =
                        _scopeFactory.CreateScope();

                    var orchestrator = scope.ServiceProvider
                        .GetRequiredService<ReservationSagaOrchestrator>();

                    await orchestrator
                        .HandlePaymentFailedAsync(message);
                });

        using var refundedSubscription =
        await _bus.PubSub.SubscribeAsync<PaymentRefundedEvent>(
            "booking-service-payment-refunded",
            async message =>
            {
                using var scope = _scopeFactory.CreateScope();

                var orchestrator = scope.ServiceProvider
                    .GetRequiredService<ReservationSagaOrchestrator>();

                await orchestrator.HandlePaymentRefundedAsync(message);
            });
            
        await Task.Delay(
            Timeout.Infinite,
            stoppingToken);
    }
}