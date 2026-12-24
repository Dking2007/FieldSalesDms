using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Một trang của danh sách dài, 25 dòng (design-system.md 6c).</summary>
public sealed record PagedList<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize)
{
    public int Pages => Math.Max(1, (Total + PageSize - 1) / PageSize);
}

public static class PagedListExtensions
{
    /// <summary>Đếm và lấy một trang ở máy chủ CSDL. Số trang vượt quá thì lấy trang cuối.</summary>
    public static async Task<PagedList<T>> ToPagedAsync<T>(this IQueryable<T> q, int page, int pageSize = 25)
    {
        var total = await q.CountAsync();
        page = Math.Clamp(page, 1, Math.Max(1, (total + pageSize - 1) / pageSize));
        return new(await q.Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(), total, page, pageSize);
    }
}
