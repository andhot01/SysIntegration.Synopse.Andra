namespace Shared.Contracts.Commands;

public record RefundPaymentCommand(
    Guid ReservationId,
    Guid PaymentId
);