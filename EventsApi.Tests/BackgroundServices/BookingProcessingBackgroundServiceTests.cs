using EventsApi.BackgroundServices;
using EventsApi.Data;
using EventsApi.Models;
using EventsApi.Models.Enums;
using EventsApi.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace EventsApi.Tests.BackgroundServices;

public class BookingProcessingBackgroundServiceTests : IDisposable
{
    private static readonly DateTime DefaultStart = new(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime DefaultEnd = new(2026, 6, 1, 14, 0, 0, DateTimeKind.Utc);
    private const int DefaultTotalSeats = 10;

    private readonly ConfirmationFailureInterceptor _interceptor = new();
    private readonly ServiceProvider _serviceProvider;

    public BookingProcessingBackgroundServiceTests()
    {
        _serviceProvider = TestServiceProviderFactory.Create(_interceptor);
    }

    [Fact]
    public async Task ProcessBooking_Pending_ConfirmsBooking()
    {
        var booking = (await SeedBookingsAsync(1)).Single();

        await RunBackgroundServiceAsync(async () =>
        {
            var processed = await WaitForBookingStatusAsync(
                booking.Id,
                BookingStatus.Confirmed);

            processed.Status.Should().Be(BookingStatus.Confirmed);
            processed.ProcessedAt.Should().NotBeNull();

            processed.Event.TotalSeats.Should().Be(DefaultTotalSeats);
            processed.Event.AvailableSeats.Should().Be(DefaultTotalSeats - 1);
        });
    }

    [Fact]
    public async Task ProcessBookings_MultiplePending_ConfirmsAll()
    {
        var bookings = await SeedBookingsAsync(3);

        await RunBackgroundServiceAsync(async () =>
        {
            var processed = await Task.WhenAll(
                bookings.Select(b => WaitForBookingStatusAsync(
                    b.Id,
                    BookingStatus.Confirmed)));

            processed.Should().OnlyContain(b =>
                b.Status == BookingStatus.Confirmed &&
                b.ProcessedAt != null);

            processed.Should().OnlyContain(b =>
                b.Event.AvailableSeats == DefaultTotalSeats - 3);
        });
    }

    [Fact]
    public async Task ProcessBookings_AlreadyProcessed_DoesNotChangeBookings()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        var bookings = await SeedBookingsAsync(3);

        var confirmedId = bookings[0].Id;
        var rejectedId = bookings[1].Id;
        var pendingId = bookings[2].Id;

        var processedAt = DateTime.UtcNow;

        await using (var scope = _serviceProvider.CreateAsyncScope())
        {
            var dbContext = scope.ServiceProvider
                .GetRequiredService<AppDbContext>();

            var confirmed = await dbContext.Bookings
                .SingleAsync(b => b.Id == confirmedId, cancellationToken);

            var rejected = await dbContext.Bookings
                .Include(b => b.Event)
                .SingleAsync(b => b.Id == rejectedId, cancellationToken);

            confirmed.Confirm(processedAt);

            rejected.Reject(processedAt);
            rejected.Event.ReleaseSeats();

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await RunBackgroundServiceAsync(async () =>
        {
            await WaitForBookingStatusAsync(
                pendingId,
                BookingStatus.Confirmed);

            var confirmed = await GetStoredBookingAsync(confirmedId);
            var rejected = await GetStoredBookingAsync(rejectedId);

            confirmed.Status.Should().Be(BookingStatus.Confirmed);
            confirmed.ProcessedAt.Should().Be(processedAt);

            rejected.Status.Should().Be(BookingStatus.Rejected);
            rejected.ProcessedAt.Should().Be(processedAt);

            rejected.Event.AvailableSeats.Should()
                .Be(DefaultTotalSeats - 2);
        });
    }

    [Fact]
    public async Task ProcessBooking_OnFailure_RejectsBookingAndReleasesSeats()
    {
        var booking = (await SeedBookingsAsync(
            count: 1,
            totalSeats: 1)).Single();

        _interceptor.FailForBookingId = booking.Id;

        await RunBackgroundServiceAsync(async () =>
        {
            var processed = await WaitForBookingStatusAsync(
                booking.Id,
                BookingStatus.Rejected);

            processed.Status.Should().Be(BookingStatus.Rejected);
            processed.ProcessedAt.Should().NotBeNull();

            processed.Event.TotalSeats.Should().Be(1);
            processed.Event.AvailableSeats.Should().Be(1);
        });
    }

    [Fact]
    public async Task StopAsync_Cancellation_StopsBackgroundService()
    {
        var booking = (await SeedBookingsAsync(1)).Single();

        using var backgroundService = CreateBackgroundService(
            pollInterval: TimeSpan.FromMinutes(1));

        await backgroundService.StartAsync(CancellationToken.None);

        try
        {
            await WaitForBookingStatusAsync(
                booking.Id,
                BookingStatus.Confirmed);
        }
        finally
        {
            await StopBackgroundServiceAsync(backgroundService);
        }
    }

    private BookingProcessingBackgroundService CreateBackgroundService(
        TimeSpan? pollInterval = null)
    {
        return new BookingProcessingBackgroundService(
            _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<BookingProcessingBackgroundService>.Instance,
            _serviceProvider.GetRequiredService<BookingSynchronization>(),
            processingDelay: TimeSpan.Zero,
            pollInterval: pollInterval ?? TimeSpan.FromMilliseconds(10));
    }

    private async Task RunBackgroundServiceAsync(Func<Task> action)
    {
        using var backgroundService = CreateBackgroundService();

        await backgroundService.StartAsync(CancellationToken.None);

        try
        {
            await action();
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

        backgroundService.ExecuteTask.Should().NotBeNull();
        backgroundService.ExecuteTask!
            .IsCompletedSuccessfully.Should().BeTrue();
    }

    private async Task<List<Booking>> SeedBookingsAsync(int count, int totalSeats = DefaultTotalSeats)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        var eventData = new Event(
            "Концерт",
            DefaultStart,
            DefaultEnd,
            totalSeats);

        dbContext.Events.Add(eventData);

        await dbContext.SaveChangesAsync();

        var bookings = new List<Booking>();

        for (var i = 0; i < count; i++)
        {
            eventData.TryReserveSeats().Should().BeTrue();

            var booking = Booking.CreatePending(
                eventData.Id,
                DateTime.UtcNow);

            dbContext.Bookings.Add(booking);

            bookings.Add(booking);
        }

        await dbContext.SaveChangesAsync();

        return bookings;
    }

    private async Task<Booking> GetStoredBookingAsync(Guid bookingId, CancellationToken cancellationToken = default)
    {
        await using var scope = _serviceProvider.CreateAsyncScope();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<AppDbContext>();

        return await dbContext.Bookings
            .AsNoTracking()
            .Include(b => b.Event)
            .SingleAsync(b => b.Id == bookingId, cancellationToken);
    }

    private async Task<Booking> WaitForBookingStatusAsync(Guid bookingId, BookingStatus expectedStatus)
    {
        using var timeout = new CancellationTokenSource(
            TimeSpan.FromSeconds(10));

        while (true)
        {
            var booking = await GetStoredBookingAsync(
                bookingId,
                timeout.Token);

            if (booking.Status == expectedStatus)
                return booking;

            await Task.Delay(
                TimeSpan.FromMilliseconds(20),
                timeout.Token);
        }
    }

    public void Dispose()
    {
        _serviceProvider.Dispose();
    }

    private sealed class ConfirmationFailureInterceptor : SaveChangesInterceptor
    {
        public Guid? FailForBookingId { get; set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            var shouldFail = eventData.Context!
                .ChangeTracker
                .Entries<Booking>()
                .Any(entry =>
                    entry.State == EntityState.Modified &&
                    entry.Entity.Id == FailForBookingId &&
                    entry.Entity.Status == BookingStatus.Confirmed);

            if (shouldFail)
            {
                throw new DbUpdateException("Simulated booking confirmation failure");
            }

            return base.SavingChangesAsync(
                eventData,
                result,
                cancellationToken);
        }
    }
}
