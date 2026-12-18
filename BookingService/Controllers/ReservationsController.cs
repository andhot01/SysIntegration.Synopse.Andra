using BookingService.Data;
using BookingService.DTOs;
using BookingService.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookingService.Controllers;

[ApiController]
[Route("api/reservations")]
public class ReservationsController : ControllerBase
{
    private readonly ReservationService _reservationService;
    private readonly BookingDbContext _db;
    private readonly ReservationSagaOrchestrator _orchestrator;

    public ReservationsController(
        ReservationService reservationService,
        BookingDbContext db,
        ReservationSagaOrchestrator orchestrator)
    {
        _reservationService = reservationService;
        _db = db;
        _orchestrator = orchestrator;
    }

    [HttpPost]
    public async Task<IActionResult> Create(
        CreateReservationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.CustomerId) ||
            request.TicketQuantity < 1 ||
            request.TicketQuantity > 2)
        {
            return BadRequest("Invalid reservation request.");
        }

        var reservation = await _reservationService.ReserveAsync(
            request.CustomerId,
            request.TicketQuantity);

        if (reservation is null)
        {
            return Conflict("Not enough tickets available.");
        }

        await _orchestrator.StartAsync(reservation);

        return CreatedAtAction(
            nameof(GetById),
            new { id = reservation.Id },
            reservation);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var reservation = await _db.Reservations.FindAsync(id);

        if (reservation is null)
        {
            return NotFound();
        }

        return Ok(reservation);
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        return Ok(await _db.Reservations.ToListAsync());
    }

    [HttpGet("inventory")]
    public async Task<IActionResult> GetInventory()
    {
        return Ok(await _db.TicketInventories.FindAsync(1));
    }
}