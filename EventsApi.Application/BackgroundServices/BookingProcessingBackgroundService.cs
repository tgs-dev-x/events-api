using EventsApi.Application.Data;
using EventsApi.Application.Data.Repositories;
using EventsApi.Application.Services;
using EventsApi.Domain.Entities.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace EventsApi.Application.BackgroundServices;

internal sealed class BookingProcessingBackgroundService : BackgroundService
{
    private readonly TimeSpan _processingDelay;
    private readonly TimeSpan _pollInterval;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<BookingProcessingBackgroundService> _logger;

    private readonly BookingSynchronization _synchronization;

    public BookingProcessingBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<BookingProcessingBackgroundService> logger,
        BookingSynchronization synchronization,
        TimeSpan? processingDelay = null,
        TimeSpan? pollInterval = null)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _synchronization = synchronization;

        _processingDelay = processingDelay ?? TimeSpan.FromSeconds(2);
        _pollInterval = pollInterval ?? TimeSpan.FromSeconds(1);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Booking background service started");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessPendingBookingsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error in booking background loop");
            }

            try
            {
                await Task.Delay(_pollInterval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("Booking background service stopped");
    }

    private async Task ProcessPendingBookingsAsync(CancellationToken stoppingToken)
    {
        IReadOnlyList<Guid> pendingIds;

        await using (var scope = _scopeFactory.CreateAsyncScope())
        {
            var bookingRepository = scope.ServiceProvider
                .GetRequiredService<IBookingRepository>();

            pendingIds = await bookingRepository.FindPendingIdsAsync(stoppingToken);
        }

        if (pendingIds.Count == 0)
            return;

        _logger.LogInformation("Processing {Count} pending bookings", pendingIds.Count);

        var tasks = pendingIds
            .Select(id => ProcessBookingAsync(id, stoppingToken));
        await Task.WhenAll(tasks);
    }

    private async Task ProcessBookingAsync(Guid bookingId, CancellationToken stoppingToken)
    {
        _logger.LogInformation("Starting process booking with id: {id}", bookingId);

        await Task.Delay(_processingDelay, stoppingToken);
        await _synchronization.Gate.WaitAsync(stoppingToken);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();

            var bookingRepository = scope.ServiceProvider
                .GetRequiredService<IBookingRepository>();
            var unitOfWork = scope.ServiceProvider
                .GetRequiredService<IUnitOfWork>();

            var booking = await bookingRepository.FindByIdAsync(bookingId, trackChanges: true, stoppingToken);

            if (booking is null || booking.Status != BookingStatus.Pending)
                return;

            booking.Confirm(DateTime.UtcNow);
            await unitOfWork.SaveChangesAsync(stoppingToken);

            _logger.LogInformation("Booking {BookingId} confirmed", booking.Id);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Failed to process booking {BookingId}", bookingId);
            await RejectBookingAsync(bookingId, stoppingToken);
        }
        finally
        {
            _synchronization.Gate.Release();
        }
    }

    private async Task RejectBookingAsync(Guid bookingId, CancellationToken stoppingToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var bookingRepository = scope.ServiceProvider
                .GetRequiredService<IBookingRepository>();
        var unitOfWork = scope.ServiceProvider
            .GetRequiredService<IUnitOfWork>();

        var booking = await bookingRepository.FindByIdWithEventAsync(bookingId, stoppingToken);

        if (booking is null || booking.Status != BookingStatus.Pending)
            return;

        booking.Reject(DateTime.UtcNow);
        booking.Event.ReleaseSeats();

        await unitOfWork.SaveChangesAsync(stoppingToken);

        _logger.LogInformation("Booking {BookingId} rejected", bookingId);
    }
}
