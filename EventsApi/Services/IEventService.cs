using EventsApi.Common.Pagination;
using EventsApi.Common.Sorting;
using EventsApi.Dtos;
using EventsApi.Filtering;

namespace EventsApi.Services;

public interface IEventService
{
    Task<PaginatedResult<EventDto>> GetByFilterAsync(EventSearchCriteria criteria,
        IReadOnlyList<SortOrder<EventSortField>> sorts,
        PageParameters pageParameters,
        CancellationToken cancellationToken = default);
    Task<EventDto> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
    Task<EventDto> CreateAsync(EventSaveDto? saveDto, CancellationToken cancellationToken = default);
    Task UpdateAsync(Guid id, EventSaveDto? saveDto, CancellationToken cancellationToken = default);
    Task DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
