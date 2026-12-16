namespace BookingService.Models;

public class Reservation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string CustomerId { get; set; } = string.Empty;
    public int TicketQuantity { get; set; }
    public decimal TotalPrice { get; set; }

    public ReservationStatus Status { get; set; }
        = ReservationStatus.PendingPayment;

    public DateTimeOffset CreatedAt { get; set; }
        = DateTimeOffset.UtcNow;

    public DateTimeOffset ExpiresAt { get; set; }
}