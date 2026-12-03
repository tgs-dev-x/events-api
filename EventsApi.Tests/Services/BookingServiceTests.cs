using EventsApi.Data;
using EventsApi.Exceptions;
using EventsApi.Models;
using EventsApi.Models.Enums;
using EventsApi.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace EventsApi.Tests.Services;

public class BookingServiceTests : IDisposable
{
    private static CancellationToken TestToken =>
    TestContext.Current.CancellationToken;

    private static readonly DateTime DefaultCreatedAt = new(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DefaultProcessedAt = new(2026, 6, 1, 10, 0, 2, DateTimeKind.Utc);
    private static readonly DateTime DefaultStart = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DefaultEnd = new(2026, 6, 1, 14, 0, 0, DateTimeKind.Utc);
    private const int DefaultTotalSeats = 10;

    private readonly ServiceProvider _serviceProvider = TestServiceProviderFactory.Create();

    [Fact]
    public async Task CreateBookingAsync_ExistingEvent_ReturnsPendingDtoAndSavesBooking()
    {
        var eventData = await SeedEventAsync();

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IBookingService>();

        var result = await service.CreateBookingAsync(eventData.Id, TestToken);

        result.Id.Should().NotBeEmpty();
        result.Status.Should().Be(BookingStatus.Pending);
        result.EventId.Should().Be(eventData.Id);
        result.ProcessedAt.Should().BeNull();

        var bookings = await GetStoredBookingsAsync();

        var stored = bookings.Should().ContainSingle().Which;

        stored.Id.Should().Be(result.Id);
        stored.EventId.Should().Be(eventData.Id);
        stored.Status.Should().Be(BookingStatus.Pending);
        stored.ProcessedAt.Should().BeNull();
    }

    [Fact]
    public async Task CreateBookingAsync_NonExistingEvent_ThrowsNotFoundExAndDoesntSave()
    {
        var eventId = Guid.NewGuid();

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IBookingService>();

        var act = () => service.CreateBookingAsync(eventId);

        await act.Should().ThrowAsync<NotFoundException>();

        (await GetStoredBookingsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task CreateBookingAsync_MultipleForSameEvent_ReturnsUniqueIds()
    {
        var eventData = await SeedEventAsync();

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IBookingService>();

        var first = await service.CreateBookingAsync(eventData.Id, TestToken);
        var second = await service.CreateBookingAsync(eventData.Id, TestToken);
        var third = await service.CreateBookingAsync(eventData.Id, TestToken);

        first.Id.Should().NotBeEmpty();
        second.Id.Should().NotBeEmpty();
        third.Id.Should().NotBeEmpty();

        first.Id.Should().NotBe(second.Id);
        second.Id.Should().NotBe(third.Id);
        first.Id.Should().NotBe(third.Id);

        first.EventId.Should().Be(eventData.Id);
        second.EventId.Should().Be(eventData.Id);
        third.EventId.Should().Be(eventData.Id);

        var bookings = await GetStoredBookingsAsync();

        bookings.Should().HaveCount(3);

        bookings.Select(b => b.Id)
            .Should().BeEquivalentTo(
                [first.Id, second.Id, third.Id]);
    }

    [Fact]
    public async Task GetBookingByIdAsync_Existing_ReturnsMappedDto()
    {
        var eventData = await SeedEventAsync();
        var stored = await SeedBookingAsync(eventData.Id);

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IBookingService>();

        var result = await service.GetBookingByIdAsync(stored.Id, TestToken);

        result.Id.Should().Be(stored.Id);
        result.EventId.Should().Be(eventData.Id);
        result.Status.Should().Be(BookingStatus.Pending);
        result.CreatedAt.Should().Be(DefaultCreatedAt);
        result.ProcessedAt.Should().BeNull();
    }

    [Theory]
    [InlineData(BookingStatus.Confirmed)]
    [InlineData(BookingStatus.Rejected)]
    public async Task GetBookingByIdAsync_AfterStatusChange_ReturnsUpdatedStatus(BookingStatus newStatus)
    {
        var eventData = await SeedEventAsync();
        var stored = await SeedBookingAsync(eventData.Id);

        await ChangeBookingStatusAsync(stored.Id, newStatus);

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IBookingService>();

        var result = await service.GetBookingByIdAsync(stored.Id, TestToken);

        result.Status.Should().Be(newStatus);
        result.ProcessedAt.Should().Be(DefaultProcessedAt);
    }

    [Fact]
    public async Task GetBookingByIdAsync_NonExisting_ThrowsNotFoundEx()
    {
        var bookingId = Guid.NewGuid();

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IBookingService>();

        var act = () => service.GetBookingByIdAsync(bookingId);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Fact]
    public async Task CreateBookingAsync_AvailableSeats_DecreasesSeatsAndSavesEvent()
    {
        var eventData = await SeedEventAsync(totalSeats: 3);

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IBookingService>();

        var result = await service.CreateBookingAsync(eventData.Id, TestToken);

        result.EventId.Should().Be(eventData.Id);
        result.Status.Should().Be(BookingStatus.Pending);

        var storedEvent = await GetStoredEventAsync(eventData.Id);

        storedEvent.TotalSeats.Should().Be(3);
        storedEvent.AvailableSeats.Should().Be(2);

        var bookings = await GetStoredBookingsAsync();

        var storedBooking = bookings.Should().ContainSingle().Which;

        storedBooking.Id.Should().Be(result.Id);
        storedBooking.EventId.Should().Be(eventData.Id);
        storedBooking.Status.Should().Be(BookingStatus.Pending);
    }

    [Fact]
    public async Task CreateBookingAsync_NoSeats_ThrowsAndDoesNotSaveExtraBooking()
    {
        var eventData = await SeedEventAsync(totalSeats: 1);

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IBookingService>();

        var first = await service.CreateBookingAsync(eventData.Id, TestToken);

        var act = () => service.CreateBookingAsync(eventData.Id);

        await act.Should().ThrowAsync<NoAvailableSeatsException>();

        var bookings = await GetStoredBookingsAsync();

        var storedBooking = bookings.Should().ContainSingle().Which;

        storedBooking.Id.Should().Be(first.Id);

        var storedEvent = await GetStoredEventAsync(eventData.Id);

        storedEvent.AvailableSeats.Should().Be(0);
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
        var eventData = await SeedEventAsync(totalSeats: totalSeats);

        var start = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(0, requestCount)
            .Select(_ => Task.Run(async () =>
            {
                await start.Task;

                await using var scope = _serviceProvider.CreateAsyncScope();

                var service = scope.ServiceProvider
                    .GetRequiredService<IBookingService>();

                try
                {
                    var booking = await service.CreateBookingAsync(eventData.Id);

                    return (Guid?)booking.Id;
                }
                catch (NoAvailableSeatsException)
                {
                    return (Guid?)null;
                }
            }))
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

        var bookings = await GetStoredBookingsAsync();

        bookings.Should().HaveCount(expectedSuccesses);

        bookings.Select(b => b.Id)
            .Should().BeEquivalentTo(successfulIds);

        bookings.Should().OnlyContain(b =>
            b.EventId == eventData.Id &&
            b.Status == BookingStatus.Pending);

        var storedEvent = await GetStoredEventAsync(eventData.Id);

        storedEvent.TotalSeats.Should().Be(totalSeats);

        storedEvent.AvailableSeats
            .Should().Be(totalSeats - expectedSuccesses);
    }

    [Fact]
    public async Task CreateBookingAsync_ReleaseSeats_AfterBookingRejected_RestoresAvailableSeats()
    {
        var eventData = await SeedEventAsync(totalSeats: 1);

        await using var scope = _serviceProvider.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<IBookingService>();

        var result = await service.CreateBookingAsync(eventData.Id, TestToken);

        var storedEvent = await GetStoredEventAsync(eventData.Id);

        storedEvent.AvailableSeats.Should().Be(0);

        await ChangeBookingStatusAsync(result.Id, BookingStatus.Rejected);

        var updatedEvent = await GetStoredEventAsync(eventData.Id);

        updatedEvent.AvailableSeats.Should().Be(1);

        var bookings = await GetStoredBookingsAsync();

        var storedBooking = bookings.Should().ContainSingle().Which;

        storedBooking.Status.Should().Be(BookingStatus.Rejected);
        storedBooking.ProcessedAt.Should().Be(DefaultProcessedAt);
    }

    [Fact]
    public async Task CreateBookingAsync_AfterRejectAndReleaseSeats_Succeeds()
    {
        var eventData = await SeedEventAsync(totalSeats: 1);

        Guid firstBookingId;

        await using (var scope = _serviceProvider.CreateAsyncScope())
        {
            var service = scope.ServiceProvider
                .GetRequiredService<IBookingService>();

            var first = await service.CreateBookingAsync(eventData.Id, TestToken);

            firstBookingId = first.Id;

            var bookWhenFull = () =>
                service.CreateBookingAsync(eventData.Id);

            await bookWhenFull.Should()
                .ThrowAsync<NoAvailableSeatsException>();
        }

        await ChangeBookingStatusAsync(firstBookingId, BookingStatus.Rejected);

        await using var secondScope = _serviceProvider.CreateAsyncScope();

        var secondService = secondScope.ServiceProvider
            .GetRequiredService<IBookingService>();

        var second = await secondService.CreateBookingAsync(eventData.Id, TestToken);

        second.Id.Should().NotBeEmpty().And.NotBe(firstBookingId);
        second.EventId.Should().Be(eventData.Id);
        second.Status.Should().Be(BookingStatus.Pending);
        second.ProcessedAt.Should().BeNull();

        var storedEvent = await GetStoredEventAsync(eventData.Id);

        storedEvent.AvailableSeats.Should().Be(0);

        var bookings = await GetStoredBookingsAsync();

        bookings.Should().HaveCount(2);

        bookings.Should().ContainSingle(b =>
            b.Id == firstBookingId &&
            b.Status == BookingStatus.Rejected);

        bookings.Should().ContainSingle(b =>
            b.Id == second.Id &&
            b.Status == BookingStatus.Pending);
    }

    private async Task<Event> SeedEventAsync(
        string title = "Концерт",
        DateTime? startAt = null,
        DateTime? endAt = null,
        int totalSeats = DefaultTotalSeats)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        var model = new Event(
            title,
            startAt ?? DefaultStart,
            endAt ?? DefaultEnd,
            totalSeats);

        dbContext.Events.Add(model);

        await dbContext.SaveChangesAsync();

        return model;
    }

    private async Task<Booking> SeedBookingAsync(Guid eventId)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        var eventData = await dbContext.Events
            .SingleAsync(e => e.Id == eventId);

        eventData.TryReserveSeats().Should().BeTrue();

        var booking = Booking.CreatePending(
            eventId,
            DefaultCreatedAt);

        dbContext.Bookings.Add(booking);

        await dbContext.SaveChangesAsync();

        return booking;
    }

    private async Task<Event> GetStoredEventAsync(Guid eventId)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        return await dbContext.Events
            .AsNoTracking()
            .SingleAsync(e => e.Id == eventId);
    }

    private async Task<List<Booking>> GetStoredBookingsAsync()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        return await dbContext.Bookings
            .AsNoTracking()
            .ToListAsync();
    }

    private async Task ChangeBookingStatusAsync(
        Guid bookingId,
        BookingStatus newStatus)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        var booking = await dbContext.Bookings
            .Include(b => b.Event)
            .SingleAsync(b => b.Id == bookingId);

        switch (newStatus)
        {
            case BookingStatus.Confirmed:
                booking.Confirm(DefaultProcessedAt);
                break;

            case BookingStatus.Rejected:
                booking.Reject(DefaultProcessedAt);
                booking.Event.ReleaseSeats();
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(newStatus));
        }

        await dbContext.SaveChangesAsync();
    }

    public void Dispose()
    {
        _serviceProvider.Dispose();
    }
}
