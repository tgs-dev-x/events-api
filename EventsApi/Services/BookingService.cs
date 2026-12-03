using EventsApi.Data;
using EventsApi.Dtos;
using EventsApi.Exceptions;
using EventsApi.Mappers;
using EventsApi.Models;
using Microsoft.EntityFrameworkCore;

namespace EventsApi.Services;

public class BookingService : IBookingService
{
    private readonly AppDbContext _dbContext;
    private readonly BookingMapper _bookingMapper;
    private readonly BookingSynchronization _synchronization;

    public BookingService(AppDbContext dbContext, BookingMapper bookingMapper, BookingSynchronization synchronization)
    {
        _dbContext = dbContext;
        _bookingMapper = bookingMapper;
        _synchronization = synchronization;
    }

    public async Task<BookingDto> CreateBookingAsync(Guid eventId, CancellationToken cancellationToken)
    {
        await _synchronization.Gate.WaitAsync(cancellationToken);
        try
        {
            var currentEvent = await _dbContext.Events
                .FirstOrDefaultAsync(b => b.Id == eventId, cancellationToken)
                ?? throw new NotFoundException(nameof(Event), eventId);

            if (!currentEvent.TryReserveSeats())
                throw new NoAvailableSeatsException("No available seats for this event");

            var pending = Booking.CreatePending(eventId, DateTime.UtcNow);
            _dbContext.Bookings.Add(pending);
            await _dbContext.SaveChangesAsync(cancellationToken);

            return _bookingMapper.ToDto(pending);
        }
        finally
        {
            _synchronization.Gate.Release();
        }
    }

    public async Task<BookingDto> GetBookingByIdAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await _dbContext.Bookings
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == bookingId, cancellationToken)
            ?? throw new NotFoundException(nameof(Booking), bookingId);

        return _bookingMapper.ToDto(booking);
    }
}
