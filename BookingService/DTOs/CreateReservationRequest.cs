namespace BookingService.DTOs;

public record CreateReservationRequest(
    string CustomerId,
    int TicketQuantity
);