using EventsApi.Application.Common.Pagination;
using EventsApi.Application.Common.Sorting;
using EventsApi.Application.Filtering;
using EventsApi.Domain.Entities;

namespace EventsApi.Application.Data.Repositories;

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
