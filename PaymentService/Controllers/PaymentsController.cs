using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PaymentService.Data;
using PaymentService.Services;

namespace PaymentService.Controllers;

[ApiController]
[Route("api/payments")]
public class PaymentsController : ControllerBase
{
    private readonly PaymentDbContext _db;
    private readonly PaymentProcessor _processor;

    public PaymentsController(
        PaymentDbContext db,
        PaymentProcessor processor)
    {
        _db = db;
        _processor = processor;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        return Ok(await _db.Payments.ToListAsync());
    }

    [HttpGet("{reservationId:guid}")]
    public async Task<IActionResult> GetPayment(
        Guid reservationId)
    {
        var payment = await _db.Payments
            .SingleOrDefaultAsync(p =>
                p.ReservationId == reservationId);

        return payment is null
            ? NotFound()
            : Ok(payment);
    }

    [HttpPost("{reservationId:guid}/succeed")]
    public async Task<IActionResult> Succeed(
        Guid reservationId)
    {
        var completed = await _processor
            .CompletePaymentAsync(reservationId, true);

        return completed
            ? Ok()
            : Conflict("Payment cannot be completed.");
    }

    [HttpPost("{reservationId:guid}/fail")]
    public async Task<IActionResult> Fail(
        Guid reservationId)
    {
        var completed = await _processor
            .CompletePaymentAsync(reservationId, false);

        return completed
            ? Ok()
            : Conflict("Payment cannot be rejected.");
    }
}