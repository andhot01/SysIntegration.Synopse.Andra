namespace BookingService.Models;

public enum ReservationStatus
{
    PendingPayment,
    Confirmed,
    Cancelled,
    Expired,
    RefundPending,
    Refunded
}