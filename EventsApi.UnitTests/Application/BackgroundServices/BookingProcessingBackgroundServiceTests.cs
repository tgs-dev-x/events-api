using EventsApi.Application.BackgroundServices;
using EventsApi.Application.Data;
using EventsApi.Application.Data.Repositories;
using EventsApi.Application.Services;
using EventsApi.Domain.Entities;
using EventsApi.Domain.Entities.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace EventsApi.UnitTests.Application.BackgroundServices;

public class BookingProcessingBackgroundServiceTests : IDisposable
{
    private static CancellationToken TestToken => TestContext.Current.CancellationToken;

    private static readonly DateTime DefaultCreatedAt = new(2026, 6, 1, 10, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DefaultProcessedAt = new(2026, 6, 1, 10, 0, 2, DateTimeKind.Utc);
    private static readonly DateTime DefaultStart = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DefaultEnd = new(2026, 6, 1, 14, 0, 0, DateTimeKind.Utc);
    private const int DefaultTotalSeats = 10;

    private readonly IBookingRepository _bookingRepository = Substitute.For<IBookingRepository>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly ServiceProvider _serviceProvider;

    public BookingProcessingBackgroundServiceTests()
    {
        var services = new ServiceCollection();

        services.AddScoped<IBookingRepository>(_ => _bookingRepository);
        services.AddScoped<IUnitOfWork>(_ => _unitOfWork);
        services.AddSingleton<BookingSynchronization>();

        _serviceProvider = services.BuildServiceProvider();
    }

    [Fact]
    public async Task ProcessBooking_Pending_ConfirmsBooking()
    {
        var (eventData, bookings) = GetStoredBookings(1);
        var booking = bookings.Single();

        _bookingRepository.FindByIdAsync(booking.Id, trackChanges: true, Arg.Any<CancellationToken>())
            .Returns(booking);

        await RunBackgroundServiceAsync(booking.Id);

        booking.Status.Should().Be(BookingStatus.Confirmed);
        booking.ProcessedAt.Should().NotBeNull();

        eventData.TotalSeats.Should().Be(DefaultTotalSeats);
        eventData.AvailableSeats.Should().Be(DefaultTotalSeats - 1);

        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessBookings_MultiplePending_ConfirmsAll()
    {
        var (eventData, bookings) = GetStoredBookings(3);

        ConfigureStoredBookings(bookings);

        await RunBackgroundServiceAsync(
            bookings.Select(b => b.Id).ToArray());

        bookings.Should().OnlyContain(b =>
            b.Status == BookingStatus.Confirmed &&
            b.ProcessedAt != null);

        eventData.TotalSeats.Should().Be(DefaultTotalSeats);
        eventData.AvailableSeats.Should().Be(DefaultTotalSeats - 3);

        await _unitOfWork.Received(3).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessBookings_AlreadyProcessed_DoesNotChangeBookings()
    {
        var (eventData, bookings) = GetStoredBookings(3);

        var confirmed = bookings[0];
        var rejected = bookings[1];
        var pending = bookings[2];

        confirmed.Confirm(DefaultProcessedAt);

        rejected.Reject(DefaultProcessedAt);
        eventData.ReleaseSeats();

        ConfigureStoredBookings(bookings);

        await RunBackgroundServiceAsync(
            confirmed.Id,
            rejected.Id,
            pending.Id);

        confirmed.Status.Should().Be(BookingStatus.Confirmed);
        confirmed.ProcessedAt.Should().Be(DefaultProcessedAt);

        rejected.Status.Should().Be(BookingStatus.Rejected);
        rejected.ProcessedAt.Should().Be(DefaultProcessedAt);

        pending.Status.Should().Be(BookingStatus.Confirmed);
        pending.ProcessedAt.Should().NotBeNull();

        eventData.AvailableSeats.Should().Be(DefaultTotalSeats - 2);

        await _unitOfWork.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ProcessBooking_OnFailure_RejectsBookingAndReleasesSeats()
    {
        var (eventData, bookings) = GetStoredBookings(1, totalSeats: 1);
        var booking = bookings.Single();

        var reloadedBooking = GetReloadedBookingWithEvent(booking, eventData);

        _bookingRepository.FindByIdAsync(booking.Id, trackChanges: true, Arg.Any<CancellationToken>())
            .Returns(booking);

        _bookingRepository.FindByIdWithEventAsync(booking.Id, Arg.Any<CancellationToken>())
            .Returns(reloadedBooking);

        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns(
                _ => Task.FromException<int>(
                    new InvalidOperationException("Simulated booking confirmation failure")),
                _ => Task.FromResult(1));

        await RunBackgroundServiceAsync(booking.Id);

        booking.Status.Should().Be(BookingStatus.Confirmed);

        reloadedBooking.Status.Should().Be(BookingStatus.Rejected);
        reloadedBooking.ProcessedAt.Should().NotBeNull();

        eventData.TotalSeats.Should().Be(1);
        eventData.AvailableSeats.Should().Be(1);

        await _bookingRepository.Received(1)
            .FindByIdWithEventAsync(booking.Id, Arg.Any<CancellationToken>());

        await _unitOfWork.Received(2)
            .SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StopAsync_Cancellation_StopsBackgroundService()
    {
        var (_, bookings) = GetStoredBookings(1);
        var booking = bookings.Single();

        var saved = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        _bookingRepository.FindPendingIdsAsync(Arg.Any<CancellationToken>())
            .Returns([booking.Id]);

        _bookingRepository.FindByIdAsync(booking.Id, trackChanges: true, Arg.Any<CancellationToken>())
            .Returns(booking);

        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                saved.TrySetResult(true);
                return Task.FromResult(1);
            });

        using var backgroundService = CreateBackgroundService(
            pollInterval: TimeSpan.FromMinutes(1));

        await backgroundService.StartAsync(CancellationToken.None);

        try
        {
            await saved.Task.WaitAsync(TimeSpan.FromSeconds(10), TestToken);
        }
        finally
        {
            await StopBackgroundServiceAsync(backgroundService);
        }

        booking.Status.Should().Be(BookingStatus.Confirmed);

        backgroundService.ExecuteTask.Should().NotBeNull();
        backgroundService.ExecuteTask!.IsCompletedSuccessfully.Should().BeTrue();
    }

    private BookingProcessingBackgroundService CreateBackgroundService(TimeSpan? pollInterval = null)
    {
        return new BookingProcessingBackgroundService(
            _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<BookingProcessingBackgroundService>.Instance,
            _serviceProvider.GetRequiredService<BookingSynchronization>(),
            processingDelay: TimeSpan.Zero,
            pollInterval: pollInterval ?? TimeSpan.FromMilliseconds(10));
    }

    private async Task RunBackgroundServiceAsync(params Guid[] pendingIds)
    {
        var completed = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        _bookingRepository.FindPendingIdsAsync(Arg.Any<CancellationToken>())
            .Returns(
                _ => Task.FromResult<IReadOnlyList<Guid>>(pendingIds),
                _ =>
                {
                    completed.TrySetResult(true);
                    return Task.FromResult<IReadOnlyList<Guid>>([]);
                });

        using var backgroundService = CreateBackgroundService();

        await backgroundService.StartAsync(CancellationToken.None);

        try
        {
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestToken);
        }
        finally
        {
            await StopBackgroundServiceAsync(backgroundService);
        }
    }

    private static async Task StopBackgroundServiceAsync(BookingProcessingBackgroundService backgroundService)
    {
        using var timeout = new CancellationTokenSource(
            TimeSpan.FromSeconds(5));

        await backgroundService.StopAsync(timeout.Token);

        await backgroundService.ExecuteTask!.WaitAsync(timeout.Token);
    }

    private static (Event EventData, List<Booking> Bookings) GetStoredBookings(
        int count,
        int totalSeats = DefaultTotalSeats)
    {
        var eventData = new Event(
            "Концерт",
            DefaultStart,
            DefaultEnd,
            totalSeats);

        var bookings = new List<Booking>();

        for (var i = 0; i < count; i++)
        {
            eventData.TryReserveSeats();

            var booking = Booking.CreatePending(
                eventData.Id,
                DefaultCreatedAt);

            bookings.Add(booking);
        }

        return (eventData, bookings);
    }

    private void ConfigureStoredBookings(IEnumerable<Booking> bookings)
    {
        foreach (var booking in bookings)
        {
            _bookingRepository.FindByIdAsync(booking.Id, trackChanges: true, Arg.Any<CancellationToken>())
                .Returns(booking);
        }
    }

    private static Booking GetReloadedBookingWithEvent(Booking source, Event eventData)
    {
        var booking = Booking.CreatePending(source.EventId, source.CreatedAt);

        typeof(Booking).GetProperty(nameof(Booking.Id))!
            .SetValue(booking, source.Id);

        typeof(Booking).GetProperty(nameof(Booking.Event))!
            .SetValue(booking, eventData);

        return booking;
    }

    public void Dispose()
    {
        _serviceProvider.Dispose();
    }
}