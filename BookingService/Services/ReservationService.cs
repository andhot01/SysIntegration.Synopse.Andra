using BookingService.Data;
using BookingService.Models;
using Microsoft.EntityFrameworkCore;

namespace BookingService.Services;

public class ReservationService
{
    private readonly BookingDbContext _db;

    private const decimal TicketPrice = 500m;

    public ReservationService(BookingDbContext db)
    {
        _db = db;
    }

    public async Task<Reservation?> ReserveAsync(
        string customerId,
        int ticketQuantity)
    {
        if (ticketQuantity < 1 || ticketQuantity > 2)
        {
            throw new ArgumentOutOfRangeException(
                nameof(ticketQuantity));
        }

        await using var transaction =
            await _db.Database.BeginTransactionAsync();

        var affectedRows = await _db.TicketInventories
            .Where(i => i.Id == 1 &&
                        i.AvailableTickets >= ticketQuantity)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(
                    i => i.AvailableTickets,
                    i => i.AvailableTickets - ticketQuantity));

        if (affectedRows == 0)
        {
            await transaction.RollbackAsync();
            return null;
        }

        var now = DateTimeOffset.UtcNow;

        var reservation = new Reservation
        {
            CustomerId = customerId,
            TicketQuantity = ticketQuantity,
            TotalPrice = ticketQuantity * TicketPrice,
            Status = ReservationStatus.PendingPayment,
            CreatedAt = now,
            ExpiresAt = now.AddSeconds(30)
        };

        _db.Reservations.Add(reservation);

        await _db.SaveChangesAsync();
        await transaction.CommitAsync();

        return reservation;
    }
}