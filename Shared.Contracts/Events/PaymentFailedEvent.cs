namespace Shared.Contracts.Events;

public record PaymentFailedEvent(
    Guid ReservationId,
    Guid PaymentId,
    string Reason
);