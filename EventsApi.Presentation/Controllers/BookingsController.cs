using EventsApi.Application.Dtos;
using EventsApi.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace EventsApi.Presentation.Controllers;

[ApiController]
[Route("bookings")]
[Tags("Бронирования")]
[Produces("application/json")]
public class BookingsController : ControllerBase
{
    private readonly IBookingService _bookingService;

    public BookingsController(IBookingService bookingService)
    {
        _bookingService = bookingService;
    }

    /// <summary>
    /// Создать бронь для мероприятия
    /// </summary>
    [HttpPost("/events/{eventId:guid}/book")]
    [ProducesResponseType(typeof(BookingDto), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BookingDto>> Create(Guid eventId, CancellationToken cancellationToken)
    {
        var booking = await _bookingService.CreateBookingAsync(eventId, cancellationToken);

        return AcceptedAtAction(
            actionName: nameof(GetById),
            routeValues: new { id = booking.Id },
            value: booking);
    }

    /// <summary>
    /// Получить бронь по идентификатору
    /// </summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(BookingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BookingDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        return Ok(await _bookingService.GetBookingByIdAsync(id, cancellationToken));
    }
}
