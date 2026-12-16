namespace PaymentService.Models;

public class Payment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid ReservationId { get; set; }
    public decimal Amount { get; set; }

    public PaymentStatus Status { get; set; }
        = PaymentStatus.Pending;

    public DateTimeOffset CreatedAt { get; set; }
        = DateTimeOffset.UtcNow;
}