using EventsApi.Domain.Entities;

namespace EventsApi.Application.Data.Repositories;

public interface IBookingRepository
{
    void Add(Booking booking);
    Task<Booking?> FindByIdAsync(
        Guid id,
        bool trackChanges = true,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> FindPendingIdsAsync(CancellationToken cancellationToken = default);
    Task<Booking?> FindByIdWithEventAsync(Guid id, CancellationToken cancellationToken = default);
}
