using EventsApi.Common.Pagination;
using EventsApi.Common.Sorting;
using EventsApi.Domain.Entities;
using EventsApi.Filtering;

namespace EventsApi.Data.Repositories;

public interface IEventRepository
{
    Task<PaginatedResult<Event>> FindByFilterAsync(
        EventSearchCriteria criteria,
        IReadOnlyList<SortOrder<EventSortField>> sorts,
        PageParameters pageParameters,
        CancellationToken cancellationToken = default);
    void Add(Event @event);
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
    Task<Event?> FindByIdAsync(
        Guid id,
        bool trackChanges = true,
        CancellationToken cancellationToken = default);
}
