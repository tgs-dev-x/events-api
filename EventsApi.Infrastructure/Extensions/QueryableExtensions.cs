using EventsApi.Application.Common.Pagination;
using System.Linq.Expressions;

namespace EventsApi.Infrastructure.Extensions;

internal static class QueryableExtensions
{
    public static IQueryable<T> ApplyPagination<T>(
        this IQueryable<T> source,
        PageParameters parameters)
    {
        return source
            .Skip(parameters.GetSkip())
            .Take(parameters.GetNormalizedPageSize());
    }

    public static IOrderedQueryable<T> ApplyOrder<T, TKey>(
        this IQueryable<T> source,
        IOrderedQueryable<T>? ordered,
        Expression<Func<T, TKey>> keySelector,
        bool descending)
    {
        if (ordered is null)
            return descending
                ? source.OrderByDescending(keySelector)
                : source.OrderBy(keySelector);

        return descending
            ? ordered.ThenByDescending(keySelector)
            : ordered.ThenBy(keySelector);
    }
}
