namespace ITIExamSystem.Core.Helpers;

/// <summary>Position of the rows on screen within the full result. <c>Anchor</c> is the element id the page links jump to.</summary>
public sealed record PageInfo(int Page = 1, int TotalPages = 1, int TotalCount = 0, string? Anchor = null);

public static class Paging
{
    public const int PageSize = 50;

    // shortcut: the procedures return every row and the page is cut here, move paging into SQL when a list reaches tens of thousands of rows
    public static (IReadOnlyList<T> Items, PageInfo Info) Slice<T>(IReadOnlyList<T> all, int pageNo, string? anchor = null)
    {
        int totalPages = Math.Max(1, (all.Count + PageSize - 1) / PageSize);
        int page = Math.Clamp(pageNo, 1, totalPages);
        return (all.Skip((page - 1) * PageSize).Take(PageSize).ToList(), new PageInfo(page, totalPages, all.Count, anchor));
    }
}
