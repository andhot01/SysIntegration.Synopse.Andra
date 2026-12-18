using BookingService.Data;
using BookingService.Models;
using EasyNetQ;
using Microsoft.EntityFrameworkCore;
using Shared.Contracts.Commands;
using Shared.Contracts.Events;

namespace BookingService.Services;

public class ReservationSagaOrchestrator
{
    private readonly BookingDbContext _db;
    private readonly IBus _bus;

    public ReservationSagaOrchestrator(
        BookingDbContext db,
        IBus bus)
    {
        _db = db;
        _bus = bus;
    }

    public async Task StartAsync(Reservation reservation)
    {
        await _bus.PubSub.PublishAsync(
            new ProcessPaymentCommand(
                reservation.Id,
                reservation.TotalPrice));
    }

    public async Task HandlePaymentSucceededAsync(
        PaymentSucceededEvent message)
    {
        var now = DateTimeOffset.UtcNow;

        var confirmed = await _db.Reservations
            .Where(r =>
                r.Id == message.ReservationId &&
                r.Status == ReservationStatus.PendingPayment &&
                r.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(
                    r => r.Status,
                    ReservationStatus.Confirmed));

        if (confirmed == 1)
            return;

        await ExpireReservationAsync(message.ReservationId, now);

        await _db.Reservations
            .Where(r =>
                r.Id == message.ReservationId &&
                r.Status == ReservationStatus.Expired)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(
                    r => r.Status,
                    ReservationStatus.RefundPending));

        var refundRequired = await _db.Reservations
            .AnyAsync(r =>
                r.Id == message.ReservationId &&
                r.Status == ReservationStatus.RefundPending);

        if (refundRequired)
        {
            await _bus.PubSub.PublishAsync(
                new RefundPaymentCommand(
                    message.ReservationId,
                    message.PaymentId));
        }
    }

    public async Task HandlePaymentFailedAsync(
        PaymentFailedEvent message)
    {
        await using var transaction =
            await _db.Database.BeginTransactionAsync();

        var reservation = await _db.Reservations
            .AsNoTracking()
            .SingleOrDefaultAsync(r =>
                r.Id == message.ReservationId);

        if (reservation is null)
            return;

        var affectedRows = await _db.Reservations
            .Where(r =>
                r.Id == message.ReservationId &&
                r.Status == ReservationStatus.PendingPayment)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(
                    r => r.Status,
                    ReservationStatus.Cancelled));

        if (affectedRows == 1)
        {
            await _db.TicketInventories
                .Where(i => i.Id == 1)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(
                        i => i.AvailableTickets,
                        i => i.AvailableTickets +
                            reservation.TicketQuantity));
        }

        await transaction.CommitAsync();
    }

    public async Task ExpireReservationsAsync()
    {
        var now = DateTimeOffset.UtcNow;

        var expiredIds = await _db.Reservations
            .Where(r =>
                r.Status == ReservationStatus.PendingPayment &&
                r.ExpiresAt <= now)
            .Select(r => r.Id)
            .ToListAsync();

        foreach (var id in expiredIds)
        {
            await ExpireReservationAsync(id, now);
        }
    }

    public async Task ExpireReservationAsync(
        Guid reservationId,
        DateTimeOffset now)
    {
        await using var transaction =
            await _db.Database.BeginTransactionAsync();

        var reservation = await _db.Reservations
            .AsNoTracking()
            .SingleOrDefaultAsync(r => r.Id == reservationId);

        if (reservation is null)
            return;

        var affectedRows = await _db.Reservations
            .Where(r =>
                r.Id == reservationId &&
                r.Status == ReservationStatus.PendingPayment &&
                r.ExpiresAt <= now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(
                    r => r.Status,
                    ReservationStatus.Expired));

        if (affectedRows == 1)
        {
            await _db.TicketInventories
                .Where(i => i.Id == 1)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(
                        i => i.AvailableTickets,
                        i => i.AvailableTickets +
                            reservation.TicketQuantity));
        }

        await transaction.CommitAsync();
    }

    public async Task HandlePaymentRefundedAsync(
        PaymentRefundedEvent message)
    {
        await _db.Reservations
            .Where(r =>
                r.Id == message.ReservationId &&
                r.Status == ReservationStatus.RefundPending)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(
                    r => r.Status,
                    ReservationStatus.Refunded));
    }
}