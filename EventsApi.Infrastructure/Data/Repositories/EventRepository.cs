using EventsApi.Application.Common.Pagination;
using EventsApi.Application.Common.Sorting;
using EventsApi.Application.Data.Repositories;
using EventsApi.Application.Filtering;
using EventsApi.Domain.Entities;
using EventsApi.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace EventsApi.Infrastructure.Data.Repositories;

internal sealed class EventRepository : IEventRepository
{
    private readonly AppDbContext _dbContext;

    public EventRepository(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public void Add(Event @event)
    {
        _dbContext.Events.Add(@event);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        int deletedRows = await _dbContext.Events
                .Where(e => e.Id == id)
                .ExecuteDeleteAsync(cancellationToken);

        return deletedRows > 0;
    }

    public async Task<PaginatedResult<Event>> FindByFilterAsync(EventSearchCriteria criteria, IReadOnlyList<SortOrder<EventSortField>> sorts, PageParameters pageParameters, CancellationToken cancellationToken = default)
    {
        var query = _dbContext.Events.AsNoTracking();

        query = ApplyFilter(query, criteria);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await ApplySort(query, sorts)
           .ApplyPagination(pageParameters)
           .ToListAsync(cancellationToken);

        return new PaginatedResult<Event>
        {
            Items = items,
            Page = pageParameters.GetNormalizedPage(),
            PageSize = pageParameters.GetNormalizedPageSize(),
            TotalCount = totalCount
        };
    }

    public Task<Event?> FindByIdAsync(Guid id, bool trackChanges = true, CancellationToken cancellationToken = default)
    {
        IQueryable<Event> query = _dbContext.Events;

        if (!trackChanges)
            query = query.AsNoTracking();

        return query.FirstOrDefaultAsync(e => e.Id == id, cancellationToken);
    }

    private static IQueryable<Event> ApplyFilter(IQueryable<Event> query, EventSearchCriteria criteria)
    {
        if (!string.IsNullOrWhiteSpace(criteria.Title))
        {
            var title = criteria.Title.ToLowerInvariant();
            query = query.Where(e => e.Title.ToLower().Contains(title));
        }

        if (criteria.From.HasValue)
            query = query.Where(e => e.StartAt >= criteria.From.Value);

        if (criteria.To.HasValue)
            query = query.Where(e => e.EndAt <= criteria.To.Value);

        return query;
    }

    private static IOrderedQueryable<Event> ApplySort(IQueryable<Event> source, IReadOnlyList<SortOrder<EventSortField>> sorts)
    {
        if (sorts is null || sorts.Count == 0)
            return source
                .OrderBy(e => e.StartAt)
                .ThenBy(e => e.Id);

        IOrderedQueryable<Event>? ordered = null;

        foreach (var sort in sorts)
        {
            ordered = sort.Field switch
            {
                EventSortField.StartAt =>
                    source.ApplyOrder(ordered,
                        e => e.StartAt, sort.Descending),

                EventSortField.EndAt =>
                    source.ApplyOrder(ordered,
                        e => e.EndAt, sort.Descending),

                EventSortField.Title =>
                    source.ApplyOrder(ordered,
                        e => e.Title, sort.Descending),

                _ =>
                    source.ApplyOrder(ordered,
                        e => e.StartAt, sort.Descending)
            };
        }

        return ordered!.ThenBy(e => e.Id);
    }
}
