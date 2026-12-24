using EventsApi.Application.Data;
using EventsApi.Application.Data.Repositories;
using EventsApi.Application.Dtos;
using EventsApi.Application.Mappers;
using EventsApi.Domain.Entities;
using EventsApi.Domain.Exceptions;

namespace EventsApi.Application.Services;

internal sealed class BookingService : IBookingService
{
    private readonly IEventRepository _eventRepository;
    private readonly IBookingRepository _bookingRepository;
    private readonly IUnitOfWork _unitOfWork;
    private readonly BookingMapper _bookingMapper;
    private readonly BookingSynchronization _synchronization;

    public BookingService(IEventRepository eventRepository, IBookingRepository bookingRepository, IUnitOfWork unitOfWork, BookingMapper bookingMapper, BookingSynchronization synchronization)
    {
        _eventRepository = eventRepository;
        _bookingRepository = bookingRepository;
        _unitOfWork = unitOfWork;
        _bookingMapper = bookingMapper;
        _synchronization = synchronization;
    }

    public async Task<BookingDto> CreateBookingAsync(Guid eventId, CancellationToken cancellationToken)
    {
        await _synchronization.Gate.WaitAsync(cancellationToken);
        try
        {
            var currentEvent = await _eventRepository.FindByIdAsync(eventId, trackChanges: true, cancellationToken)
                ?? throw new NotFoundException(nameof(Event), eventId);

            if (!currentEvent.TryReserveSeats())
                throw new NoAvailableSeatsException("No available seats for this event");

            var pending = Booking.CreatePending(eventId, DateTime.UtcNow);
            _bookingRepository.Add(pending);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            return _bookingMapper.ToDto(pending);
        }
        finally
        {
            _synchronization.Gate.Release();
        }
    }

    public async Task<BookingDto> GetBookingByIdAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var booking = await _bookingRepository.FindByIdAsync(bookingId, trackChanges: false, cancellationToken)
            ?? throw new NotFoundException(nameof(Booking), bookingId);

        return _bookingMapper.ToDto(booking);
    }
}
