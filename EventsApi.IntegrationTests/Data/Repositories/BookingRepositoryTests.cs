using EventsApi.Domain.Entities;
using EventsApi.Domain.Entities.Enums;
using EventsApi.Infrastructure.Data.Repositories;
using EventsApi.IntegrationTests.Fixtures;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace EventsApi.IntegrationTests.Data.Repositories;

[Collection("PostgreSQL")]
public class BookingRepositoryTests : IAsyncLifetime
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    private static readonly DateTime DefaultStart = new(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DefaultEnd = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DefaultCreatedAt = DefaultStart.AddDays(-1);
    private static readonly DateTime DefaultProcessedAt = DefaultCreatedAt.AddMinutes(1);
    private const int DefaultTotalSeats = 10;

    private readonly PostgreSqlFixture _fixture;

    public BookingRepositoryTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
    }

    public async ValueTask InitializeAsync()
    {
        await _fixture.ResetAsync(TestToken);
    }

    public ValueTask DisposeAsync()
    {
        return ValueTask.CompletedTask;
    }

    [Fact]
    public async Task Add_ValidBooking_PersistsBooking()
    {
        var eventData = CreateEvent();
        var booking = CreateBooking(eventData);

        await SeedBookingsAsync(eventData);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new BookingRepository(dbContext);

        repository.Add(booking);
        await dbContext.SaveChangesAsync(TestToken);

        var stored = await GetStoredBookingAsync(booking.Id);

        stored.Should().NotBeNull();
        stored!.Id.Should().Be(booking.Id);
        stored.EventId.Should().Be(eventData.Id);
        stored.Status.Should().Be(BookingStatus.Pending);
        stored.CreatedAt.Should().Be(DefaultCreatedAt);
        stored.ProcessedAt.Should().BeNull();
    }

    [Theory]
    [InlineData(BookingStatus.Pending)]
    [InlineData(BookingStatus.Confirmed)]
    [InlineData(BookingStatus.Rejected)]
    public async Task FindByIdAsync_ExistingBooking_ReturnsBooking(BookingStatus status)
    {
        var eventData = CreateEvent();
        var booking = CreateBooking(eventData, status);
        var anotherBooking = CreateBooking(eventData);

        await SeedBookingsAsync(eventData, anotherBooking, booking);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new BookingRepository(dbContext);

        var result = await repository.FindByIdAsync(
            booking.Id, cancellationToken: TestToken);

        result.Should().NotBeNull();
        result!.Id.Should().Be(booking.Id);
        result.EventId.Should().Be(eventData.Id);
        result.Status.Should().Be(status);
        result.CreatedAt.Should().Be(DefaultCreatedAt);
        result.ProcessedAt.Should().Be(
            status == BookingStatus.Pending ? null : DefaultProcessedAt);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FindByIdAsync_NonExistingBooking_ReturnsNull(bool trackChanges)
    {
        var eventData = CreateEvent();
        var booking = CreateBooking(eventData);

        await SeedBookingsAsync(eventData, booking);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new BookingRepository(dbContext);

        var result = await repository.FindByIdAsync(
            Guid.NewGuid(), trackChanges, TestToken);

        result.Should().BeNull();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FindByIdAsync_ModifiedBooking_PersistsChangesOnlyWhenTracked(bool trackChanges)
    {
        var eventData = CreateEvent();
        var booking = CreateBooking(eventData);

        await SeedBookingsAsync(eventData, booking);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new BookingRepository(dbContext);

        var result = await repository.FindByIdAsync(
            booking.Id, trackChanges, TestToken);

        result!.Confirm(DefaultProcessedAt);

        await dbContext.SaveChangesAsync(TestToken);

        var stored = await GetStoredBookingAsync(booking.Id);

        stored.Should().NotBeNull();
        stored!.Status.Should().Be(
            trackChanges ? BookingStatus.Confirmed : BookingStatus.Pending);

        stored.ProcessedAt.Should().Be(
            trackChanges ? DefaultProcessedAt : null);
    }

    [Fact]
    public async Task FindByIdWithEventAsync_ExistingBooking_ReturnsBookingWithEvent()
    {
        var eventData = CreateEvent();
        var booking = CreateBooking(eventData);

        var anotherEvent = CreateEvent(title: "Выставка");
        var anotherBooking = CreateBooking(anotherEvent);

        await SeedBookingsAsync(anotherEvent, anotherBooking);
        await SeedBookingsAsync(eventData, booking);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new BookingRepository(dbContext);

        var result = await repository.FindByIdWithEventAsync(
            booking.Id, TestToken);

        result.Should().NotBeNull();
        result!.Id.Should().Be(booking.Id);
        result.EventId.Should().Be(eventData.Id);
        result.Status.Should().Be(BookingStatus.Pending);

        result.Event.Should().NotBeNull();
        result.Event.Id.Should().Be(eventData.Id);
        result.Event.Title.Should().Be(eventData.Title);
        result.Event.StartAt.Should().Be(eventData.StartAt);
        result.Event.EndAt.Should().Be(eventData.EndAt);
        result.Event.TotalSeats.Should().Be(eventData.TotalSeats);
        result.Event.AvailableSeats.Should().Be(eventData.AvailableSeats);
    }

    [Fact]
    public async Task FindByIdWithEventAsync_NonExistingBooking_ReturnsNull()
    {
        var eventData = CreateEvent();
        var booking = CreateBooking(eventData);

        await SeedBookingsAsync(eventData, booking);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new BookingRepository(dbContext);

        var result = await repository.FindByIdWithEventAsync(
            Guid.NewGuid(), TestToken);

        result.Should().BeNull();
    }

    [Fact]
    public async Task FindByIdWithEventAsync_ModifiedBookingAndEvent_PersistsChanges()
    {
        var eventData = CreateEvent();
        var booking = CreateBooking(eventData);

        await SeedBookingsAsync(eventData, booking);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new BookingRepository(dbContext);

        var result = await repository.FindByIdWithEventAsync(
            booking.Id, TestToken);

        result!.Reject(DefaultProcessedAt);
        result.Event.ReleaseSeats();

        await dbContext.SaveChangesAsync(TestToken);

        await using var verificationContext = _fixture.CreateDbContext();

        var storedBooking = await verificationContext.Bookings
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == booking.Id, TestToken);

        var storedEvent = await verificationContext.Events
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == eventData.Id, TestToken);

        storedBooking.Should().NotBeNull();
        storedBooking!.Status.Should().Be(BookingStatus.Rejected);
        storedBooking.ProcessedAt.Should().Be(DefaultProcessedAt);

        storedEvent.Should().NotBeNull();
        storedEvent!.AvailableSeats.Should().Be(DefaultTotalSeats);
        storedEvent.TotalSeats.Should().Be(DefaultTotalSeats);
    }

    [Fact]
    public async Task FindPendingIdsAsync_MixedBookingStatuses_ReturnsOnlyPendingIds()
    {
        var firstEvent = CreateEvent();

        var firstPending = CreateBooking(firstEvent);
        var confirmed = CreateBooking(firstEvent, BookingStatus.Confirmed);
        var rejected = CreateBooking(firstEvent, BookingStatus.Rejected);

        var secondEvent = CreateEvent(title: "Выставка");

        var secondPending = CreateBooking(secondEvent);
        var thirdPending = CreateBooking(secondEvent);

        await SeedBookingsAsync(firstEvent, firstPending, confirmed, rejected);
        await SeedBookingsAsync(secondEvent, secondPending, thirdPending);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new BookingRepository(dbContext);

        var result = await repository.FindPendingIdsAsync(TestToken);

        result.Should().BeEquivalentTo(
            [firstPending.Id, secondPending.Id, thirdPending.Id]);
    }

    [Fact]
    public async Task FindPendingIdsAsync_NoPendingBookings_ReturnsEmptyResult()
    {
        var eventData = CreateEvent();

        var confirmed = CreateBooking(eventData, BookingStatus.Confirmed);
        var rejected = CreateBooking(eventData, BookingStatus.Rejected);

        await SeedBookingsAsync(eventData, confirmed, rejected);

        await using var dbContext = _fixture.CreateDbContext();
        var repository = new BookingRepository(dbContext);

        var result = await repository.FindPendingIdsAsync(TestToken);

        result.Should().BeEmpty();
    }

    [Fact]
    public async Task FindPendingIdsAsync_EmptyDatabase_ReturnsEmptyResult()
    {
        await using var dbContext = _fixture.CreateDbContext();
        var repository = new BookingRepository(dbContext);

        var result = await repository.FindPendingIdsAsync(TestToken);

        result.Should().BeEmpty();
    }

    private async Task SeedBookingsAsync(Event eventData, params Booking[] bookings)
    {
        await using var dbContext = _fixture.CreateDbContext();

        dbContext.Events.Add(eventData);
        dbContext.Bookings.AddRange(bookings);

        await dbContext.SaveChangesAsync(TestToken);
    }

    private async Task<Booking?> GetStoredBookingAsync(Guid id)
    {
        await using var dbContext = _fixture.CreateDbContext();

        return await dbContext.Bookings
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == id, TestToken);
    }

    private static Event CreateEvent(string title = "Концерт") =>
        new(title, DefaultStart, DefaultEnd, DefaultTotalSeats);

    private static Booking CreateBooking(Event eventData, BookingStatus status = BookingStatus.Pending)
    {
        eventData.TryReserveSeats();

        var booking = Booking.CreatePending(eventData.Id, DefaultCreatedAt);

        if (status == BookingStatus.Confirmed)
        {
            booking.Confirm(DefaultProcessedAt);
        }
        else if (status == BookingStatus.Rejected)
        {
            booking.Reject(DefaultProcessedAt);
            eventData.ReleaseSeats();
        }

        return booking;
    }
}
