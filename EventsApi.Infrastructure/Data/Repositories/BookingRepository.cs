using EventsApi.Application.Data.Repositories;
using EventsApi.Domain.Entities;
using EventsApi.Domain.Entities.Enums;
using Microsoft.EntityFrameworkCore;

namespace EventsApi.Infrastructure.Data.Repositories;

internal sealed class BookingRepository : IBookingRepository
{
    private readonly AppDbContext _dbContext;

    public BookingRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public void Add(Booking booking)
    {
        _dbContext.Bookings.Add(booking);
    }

    public Task<Booking?> FindByIdAsync(Guid id, bool trackChanges = true, CancellationToken cancellationToken = default)
    {
        IQueryable<Booking> query = _dbContext.Bookings;

        if (!trackChanges)
            query = query.AsNoTracking();

        return query.FirstOrDefaultAsync(b => b.Id == id, cancellationToken);
    }

    public Task<Booking?> FindByIdWithEventAsync(Guid id, CancellationToken cancellationToken = default)
    {
        return _dbContext.Bookings
            .Include(b => b.Event)
            .FirstOrDefaultAsync(b => b.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> FindPendingIdsAsync(CancellationToken cancellationToken = default)
    {
        return await _dbContext.Bookings
                .Where(b => b.Status == BookingStatus.Pending)
                .Select(b => b.Id)
                .ToListAsync(cancellationToken);
    }
}
