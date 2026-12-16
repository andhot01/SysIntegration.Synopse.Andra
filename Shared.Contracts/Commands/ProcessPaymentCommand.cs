namespace Shared.Contracts.Commands;

public record ProcessPaymentCommand(
    Guid ReservationId,
    decimal Amount
);