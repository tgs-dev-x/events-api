using EventsApi.Dtos;

namespace EventsApi.Services;

public interface IBookingService
{
    Task<BookingDto> CreateBookingAsync(Guid eventId, CancellationToken cancellationToken = default);
    Task<BookingDto> GetBookingByIdAsync(Guid bookingId, CancellationToken cancellationToken = default);
}
