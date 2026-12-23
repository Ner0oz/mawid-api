using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace Mawid.Api.Common;

public interface IPagedRequest
{
    int? Page { get; }
    int? PageSize { get; }
}

public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public static class Paging
{
    /// <summary>The query must already be ordered, or pages could repeat or skip rows.</summary>
    public static async Task<PagedResponse<T>> ToPageAsync<T>(this IQueryable<T> query, IPagedRequest request, CancellationToken cancellationToken)
    {
        var page = request.Page ?? 1;
        var pageSize = request.PageSize ?? 20;
        var total = await query.CountAsync(cancellationToken);
        var items = await query.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);

        return new PagedResponse<T>(items, page, pageSize, total);
    }

    public static void AddPagingRules<T>(this AbstractValidator<T> validator)
        where T : IPagedRequest
    {
        validator.RuleFor(r => r.Page).InclusiveBetween(1, 100_000);
        validator.RuleFor(r => r.PageSize).InclusiveBetween(1, 100);
    }
}
