using EventsApi.Application.Data;
using EventsApi.Application.Data.Repositories;
using EventsApi.Application.Mappers;
using EventsApi.Application.Services;
using EventsApi.Domain.Entities;
using EventsApi.Domain.Entities.Enums;
using EventsApi.Domain.Exceptions;
using NSubstitute;

namespace EventsApi.UnitTests.Application.Services;

public class BookingServiceTests
{
    private static CancellationToken TestToken =>
    TestContext.Current.CancellationToken;

    private static readonly DateTime DefaultCreatedAt = new(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DefaultProcessedAt = new(2026, 6, 1, 10, 0, 2, DateTimeKind.Utc);
    private static readonly DateTime DefaultStart = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DefaultEnd = new(2026, 6, 1, 14, 0, 0, DateTimeKind.Utc);
    private const int DefaultTotalSeats = 10;

    private readonly IEventRepository _eventRepository = Substitute.For<IEventRepository>();
    private readonly IBookingRepository _bookingRepository = Substitute.For<IBookingRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly BookingService _service;

    public BookingServiceTests()
    {
        _service = new BookingService(
            _eventRepository,
            _bookingRepository,
            _unitOfWork,
            new BookingMapper(),
            new BookingSynchronization());
    }

    [Fact]
    public async Task CreateBookingAsync_ExistingEvent_ReturnsPendingDtoAndSavesBooking()
    {
        var eventData = GetStoredEvent();
        Booking? addedBooking = null;

        _eventRepository.FindByIdAsync(eventData.Id, trackChanges: true, TestToken)
            .Returns(eventData);

        _bookingRepository
            .When(r => r.Add(Arg.Any<Booking>()))
            .Do(call => addedBooking = call.Arg<Booking>());

        var result = await _service.CreateBookingAsync(eventData.Id, TestToken);

        result.Id.Should().NotBeEmpty();
        result.EventId.Should().Be(eventData.Id);
        result.Status.Should().Be(BookingStatus.Pending);
        result.ProcessedAt.Should().BeNull();

        addedBooking.Should().NotBeNull();
        addedBooking!.Id.Should().Be(result.Id);
        addedBooking.EventId.Should().Be(eventData.Id);
        addedBooking.Status.Should().Be(BookingStatus.Pending);
        addedBooking.ProcessedAt.Should().BeNull();

        result.CreatedAt.Should().Be(addedBooking.CreatedAt);

        _bookingRepository.Received(1).Add(Arg.Any<Booking>());
        await _unitOfWork.Received(1).SaveChangesAsync(TestToken);
    }

    [Fact]
    public async Task CreateBookingAsync_NonExistingEvent_ThrowsNotFoundExAndDoesNotSave()
    {
        var eventId = Guid.NewGuid();

        _eventRepository.FindByIdAsync(eventId, trackChanges: true, TestToken)
            .Returns((Event?)null);

        var act = () => _service.CreateBookingAsync(eventId, TestToken);

        await act.Should().ThrowAsync<NotFoundException>();

        await _eventRepository.Received(1).FindByIdAsync(eventId, trackChanges: true, TestToken);
        _bookingRepository.DidNotReceive().Add(Arg.Any<Booking>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateBookingAsync_MultipleForSameEvent_ReturnsUniqueIds()
    {
        var eventData = GetStoredEvent();
        var addedBookings = new List<Booking>();

        _eventRepository.FindByIdAsync(eventData.Id, trackChanges: true, TestToken)
            .Returns(eventData);

        _bookingRepository
            .When(r => r.Add(Arg.Any<Booking>()))
            .Do(call => addedBookings.Add(call.Arg<Booking>()));

        var first = await _service.CreateBookingAsync(eventData.Id, TestToken);
        var second = await _service.CreateBookingAsync(eventData.Id, TestToken);
        var third = await _service.CreateBookingAsync(eventData.Id, TestToken);

        first.Id.Should().NotBeEmpty();
        second.Id.Should().NotBeEmpty();
        third.Id.Should().NotBeEmpty();

        first.Id.Should().NotBe(second.Id);
        second.Id.Should().NotBe(third.Id);
        first.Id.Should().NotBe(third.Id);

        first.EventId.Should().Be(eventData.Id);
        second.EventId.Should().Be(eventData.Id);
        third.EventId.Should().Be(eventData.Id);

        addedBookings.Should().HaveCount(3);

        addedBookings.Select(b => b.Id)
            .Should().BeEquivalentTo(
                [first.Id, second.Id, third.Id]);

        addedBookings.Should().OnlyContain(b =>
            b.EventId == eventData.Id &&
            b.Status == BookingStatus.Pending);

        _bookingRepository.Received(3).Add(Arg.Any<Booking>());
        await _unitOfWork.Received(3).SaveChangesAsync(TestToken);
    }

    [Fact]
    public async Task GetBookingByIdAsync_Existing_ReturnsMappedDto()
    {
        var stored = GetStoredBooking();

        _bookingRepository.FindByIdAsync(stored.Id, trackChanges: false, TestToken)
            .Returns(stored);

        var result = await _service.GetBookingByIdAsync(stored.Id, TestToken);

        result.Id.Should().Be(stored.Id);
        result.EventId.Should().Be(stored.EventId);
        result.Status.Should().Be(BookingStatus.Pending);
        result.CreatedAt.Should().Be(DefaultCreatedAt);
        result.ProcessedAt.Should().BeNull();
    }

    [Theory]
    [InlineData(BookingStatus.Confirmed)]
    [InlineData(BookingStatus.Rejected)]
    public async Task GetBookingByIdAsync_AfterStatusChange_ReturnsUpdatedStatus(BookingStatus newStatus)
    {
        var stored = GetStoredBooking(status: newStatus);

        _bookingRepository.FindByIdAsync(stored.Id, trackChanges: false, TestToken)
            .Returns(stored);

        var result = await _service.GetBookingByIdAsync(stored.Id, TestToken);

        result.Id.Should().Be(stored.Id);
        result.EventId.Should().Be(stored.EventId);
        result.Status.Should().Be(newStatus);
        result.CreatedAt.Should().Be(DefaultCreatedAt);
        result.ProcessedAt.Should().Be(DefaultProcessedAt);
    }

    [Fact]
    public async Task GetBookingByIdAsync_NonExisting_ThrowsNotFoundEx()
    {
        var bookingId = Guid.NewGuid();

        _bookingRepository.FindByIdAsync(bookingId, trackChanges: false, TestToken)
            .Returns((Booking?)null);

        var act = () => _service.GetBookingByIdAsync(bookingId, TestToken);

        await act.Should().ThrowAsync<NotFoundException>();

        await _bookingRepository.Received(1).FindByIdAsync(bookingId, trackChanges: false, TestToken);
    }

    [Fact]
    public async Task CreateBookingAsync_AvailableSeats_DecreasesSeatsAndSavesEvent()
    {
        var eventData = GetStoredEvent(totalSeats: 3);

        _eventRepository.FindByIdAsync(eventData.Id, trackChanges: true, TestToken)
            .Returns(eventData);

        var result = await _service.CreateBookingAsync(eventData.Id, TestToken);

        result.EventId.Should().Be(eventData.Id);
        result.Status.Should().Be(BookingStatus.Pending);

        eventData.TotalSeats.Should().Be(3);
        eventData.AvailableSeats.Should().Be(2);

        _bookingRepository.Received(1).Add(Arg.Is<Booking>(b =>
            b.Id == result.Id &&
            b.EventId == eventData.Id &&
            b.Status == BookingStatus.Pending));

        await _unitOfWork.Received(1).SaveChangesAsync(TestToken);
    }

    [Fact]
    public async Task CreateBookingAsync_NoSeats_ThrowsAndDoesNotSaveExtraBooking()
    {
        var eventData = GetStoredEvent(totalSeats: 1);
        eventData.TryReserveSeats();

        _eventRepository.FindByIdAsync(eventData.Id, trackChanges: true, TestToken)
            .Returns(eventData);

        var act = () => _service.CreateBookingAsync(eventData.Id, TestToken);

        await act.Should().ThrowAsync<NoAvailableSeatsException>();

        eventData.TotalSeats.Should().Be(1);
        eventData.AvailableSeats.Should().Be(0);

        _bookingRepository.DidNotReceive().Add(Arg.Any<Booking>());
        await _unitOfWork.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(5, 20, 5, 15)]
    [InlineData(10, 10, 10, 0)]
    public async Task CreateBookingAsync_ConcurrentRequests_RespectsCapacity(
        int totalSeats,
        int requestCount,
        int expectedSuccesses,
        int expectedFailures)
    {
        var eventData = GetStoredEvent(totalSeats: totalSeats);
        var cancellationToken = TestToken;

        _eventRepository.FindByIdAsync(eventData.Id, trackChanges: true, cancellationToken)
            .Returns(eventData);

        var start = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(0, requestCount)
            .Select(_ => Task.Run(async () =>
            {
                await start.Task;

                try
                {
                    var booking = await _service.CreateBookingAsync(eventData.Id, cancellationToken);
                    return (Guid?)booking.Id;
                }
                catch (NoAvailableSeatsException)
                {
                    return (Guid?)null;
                }
            }, cancellationToken))
            .ToArray();

        start.SetResult(true);

        var results = await Task.WhenAll(tasks);

        var successfulIds = results
            .Where(id => id.HasValue)
            .Select(id => id!.Value)
            .ToArray();

        successfulIds.Should().HaveCount(expectedSuccesses)
            .And.OnlyHaveUniqueItems()
            .And.NotContain(Guid.Empty);

        results.Count(id => !id.HasValue)
            .Should().Be(expectedFailures);

        _bookingRepository.Received(expectedSuccesses)
            .Add(Arg.Any<Booking>());

        await _unitOfWork.Received(expectedSuccesses)
            .SaveChangesAsync(cancellationToken);

        eventData.TotalSeats.Should().Be(totalSeats);
        eventData.AvailableSeats.Should().Be(totalSeats - expectedSuccesses);
    }

    [Fact]
    public async Task CreateBookingAsync_ReleaseSeats_AfterBookingRejected_RestoresAvailableSeats()
    {
        var eventData = GetStoredEvent(totalSeats: 1);
        Booking? addedBooking = null;

        _eventRepository.FindByIdAsync(eventData.Id, trackChanges: true, TestToken)
            .Returns(eventData);

        _bookingRepository
            .When(r => r.Add(Arg.Any<Booking>()))
            .Do(call => addedBooking = call.Arg<Booking>());

        await _service.CreateBookingAsync(eventData.Id, TestToken);

        var availableSeatsAfterBooking = eventData.AvailableSeats;

        addedBooking!.Reject(DefaultProcessedAt);
        eventData.ReleaseSeats();

        availableSeatsAfterBooking.Should().Be(0);
        eventData.TotalSeats.Should().Be(1);
        eventData.AvailableSeats.Should().Be(1);

        addedBooking.Status.Should().Be(BookingStatus.Rejected);
        addedBooking.ProcessedAt.Should().Be(DefaultProcessedAt);

        _bookingRepository.Received(1).Add(Arg.Any<Booking>());
        await _unitOfWork.Received(1).SaveChangesAsync(TestToken);
    }

    [Fact]
    public async Task CreateBookingAsync_AfterRejectAndReleaseSeats_Succeeds()
    {
        var eventData = GetStoredEvent(totalSeats: 1);
        var addedBookings = new List<Booking>();

        _eventRepository.FindByIdAsync(eventData.Id, trackChanges: true, TestToken)
            .Returns(eventData);

        _bookingRepository
            .When(r => r.Add(Arg.Any<Booking>()))
            .Do(call => addedBookings.Add(call.Arg<Booking>()));

        var first = await _service.CreateBookingAsync(eventData.Id, TestToken);

        var availableSeatsAfterFirstBooking = eventData.AvailableSeats;

        addedBookings[0].Reject(DefaultProcessedAt);
        eventData.ReleaseSeats();

        var second = await _service.CreateBookingAsync(eventData.Id, TestToken);

        availableSeatsAfterFirstBooking.Should().Be(0);

        second.Id.Should().NotBeEmpty().And.NotBe(first.Id);
        second.EventId.Should().Be(eventData.Id);
        second.Status.Should().Be(BookingStatus.Pending);
        second.ProcessedAt.Should().BeNull();

        eventData.TotalSeats.Should().Be(1);
        eventData.AvailableSeats.Should().Be(0);

        addedBookings.Should().HaveCount(2);

        addedBookings.Should().ContainSingle(b =>
            b.Id == first.Id &&
            b.Status == BookingStatus.Rejected);

        addedBookings.Should().ContainSingle(b =>
            b.Id == second.Id &&
            b.Status == BookingStatus.Pending);

        _bookingRepository.Received(2).Add(Arg.Any<Booking>());
        await _unitOfWork.Received(2).SaveChangesAsync(TestToken);
    }

    private static Event GetStoredEvent(
        string title = "Концерт",
        DateTime? startAt = null,
        DateTime? endAt = null,
        int totalSeats = DefaultTotalSeats) => new(
            title,
            startAt ?? DefaultStart,
            endAt ?? DefaultEnd,
            totalSeats);

    private static Booking GetStoredBooking(
        Guid? eventId = null,
        BookingStatus status = BookingStatus.Pending)
    {
        var booking = Booking.CreatePending(eventId ?? Guid.NewGuid(), DefaultCreatedAt);

        switch (status)
        {
            case BookingStatus.Confirmed:
                booking.Confirm(DefaultProcessedAt);
                break;

            case BookingStatus.Rejected:
                booking.Reject(DefaultProcessedAt);
                break;
        }

        return booking;
    }
}
