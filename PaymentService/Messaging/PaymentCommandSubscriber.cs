using EasyNetQ;
using PaymentService.Services;
using Shared.Contracts.Commands;

namespace PaymentService.Messaging;

public class PaymentCommandSubscriber : BackgroundService
{
    private readonly IBus _bus;
    private readonly IServiceScopeFactory _scopeFactory;

    public PaymentCommandSubscriber(
        IBus bus,
        IServiceScopeFactory scopeFactory)
    {
        _bus = bus;
        _scopeFactory = scopeFactory;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        using var paymentSubscription =
            await _bus.PubSub.SubscribeAsync<ProcessPaymentCommand>(
                "payment-service-process",
                async command =>
                {
                    using var scope = _scopeFactory.CreateScope();

                    var processor = scope.ServiceProvider
                        .GetRequiredService<PaymentProcessor>();

                    await processor.ProcessPaymentAsync(command);
                });

        using var refundSubscription =
            await _bus.PubSub.SubscribeAsync<RefundPaymentCommand>(
                "payment-service-refund",
                async command =>
                {
                    using var scope = _scopeFactory.CreateScope();

                    var processor = scope.ServiceProvider
                        .GetRequiredService<PaymentProcessor>();

                    await processor.RefundPaymentAsync(command);
                });

        await Task.Delay(
            Timeout.Infinite,
            stoppingToken);
    }
}