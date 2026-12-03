using EventsApi.Common.Sorting;
using EventsApi.Extensions;
using EventsApi.Filtering;
using EventsApi.Models;

namespace EventsApi.Data.Queries;

public static class EventQueryBuilder
{
    public static IQueryable<Event> ApplyFilter(IQueryable<Event> query, EventSearchCriteria criteria)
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

    public static IOrderedQueryable<Event> ApplySort(IQueryable<Event> source, IReadOnlyList<SortOrder<EventSortField>> sorts)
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
