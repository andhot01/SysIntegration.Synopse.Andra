namespace Shared.Contracts.Events;

public record PaymentSucceededEvent(
    Guid ReservationId,
    Guid PaymentId
);