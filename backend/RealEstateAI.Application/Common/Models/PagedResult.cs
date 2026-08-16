namespace RealEstateAI.Application.Common.Models;

/// <summary>
/// Standard pagination envelope. No endpoint should ever return an
/// unbounded collection (properties, assets, jobs, users) - see
/// docs/ARCHITECTURE.md's performance notes.
/// </summary>
public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}
