using EasyNetQ;
using Microsoft.EntityFrameworkCore;
using PaymentService.Data;
using PaymentService.Models;
using Shared.Contracts.Commands;
using Shared.Contracts.Events;

namespace PaymentService.Services;

public class PaymentProcessor
{
    private readonly PaymentDbContext _db;
    private readonly IBus _bus;

    public PaymentProcessor(PaymentDbContext db, IBus bus)
    {
        _db = db;
        _bus = bus;
    }

    public async Task ProcessPaymentAsync(
        ProcessPaymentCommand command)
    {
        await _db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "Payments"
                ("Id", "ReservationId", "Amount", "Status", "CreatedAt")
            VALUES
                ({Guid.NewGuid()}, {command.ReservationId},
                 {command.Amount}, {(int)PaymentStatus.Pending},
                 {DateTimeOffset.UtcNow})
            ON CONFLICT ("ReservationId") DO NOTHING
            """);
    }

    public async Task<bool> CompletePaymentAsync(
        Guid reservationId, bool succeeded)
    {
        var payment = await _db.Payments
            .AsNoTracking()
            .SingleOrDefaultAsync(p =>
                p.ReservationId == reservationId);

        if (payment is null)
            return false;

        var targetStatus = succeeded
            ? PaymentStatus.Succeeded
            : PaymentStatus.Failed;

        await _db.Payments
            .Where(p => p.Id == payment.Id &&
                        p.Status == PaymentStatus.Pending)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.Status, targetStatus));

        var current = await _db.Payments
            .AsNoTracking()
            .SingleAsync(p => p.Id == payment.Id);

        if (current.Status != targetStatus)
            return false;

        if (succeeded)
        {
            await _bus.PubSub.PublishAsync(
                new PaymentSucceededEvent(
                    current.ReservationId,
                    current.Id));
        }
        else
        {
            await _bus.PubSub.PublishAsync(
                new PaymentFailedEvent(
                    current.ReservationId,
                    current.Id,
                    "Simulated payment rejection"));
        }

        return true;
    }

    public async Task RefundPaymentAsync(
        RefundPaymentCommand command)
    {
        await _db.Payments
            .Where(p => p.Id == command.PaymentId &&
                        p.ReservationId == command.ReservationId &&
                        p.Status == PaymentStatus.Succeeded)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(p => p.Status,
                    PaymentStatus.Refunded));

        var refunded = await _db.Payments.AnyAsync(p =>
            p.Id == command.PaymentId &&
            p.ReservationId == command.ReservationId &&
            p.Status == PaymentStatus.Refunded);

        if (refunded)
        {
            await _bus.PubSub.PublishAsync(
                new PaymentRefundedEvent(
                    command.ReservationId,
                    command.PaymentId));
        }
    }
}