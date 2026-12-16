namespace Shared.Contracts.Events;

public record PaymentRefundedEvent(
    Guid ReservationId,
    Guid PaymentId
);