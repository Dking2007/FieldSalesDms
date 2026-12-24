using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Insights;

/// <summary>
/// Tổng hợp <see cref="SalesCube"/> (market-intelligence §1, §4). Số bán cộng từ <see cref="ChainFacts.Sales"/> (phiếu đơn đã vào sổ, chưa hủy, theo ngày nghiệp vụ),
/// đúng nguồn của Báo cáo tổng hợp, Báo cáo theo ngày và Diễn biến (BR-222), nên cộng một ngày ở đây bằng đúng số ngày đó ở các màn kia.
/// Mỗi lần tính lại một ngày là xóa rồi ghi lại cả ngày đó trong một giao dịch: chạy lại ra cùng kết quả.
/// </summary>
public sealed class SalesCubeService(AppDbContext db, ScopeService scope, ChainFacts chain, ILogger<SalesCubeService> log)
{
    /// <summary>Mỗi đêm luôn tính lại chừng này ngày gần nhất (sửa phiếu, đổi loại điểm bán không làm đổi giờ sửa phiếu), cộng các ngày có phiếu vừa sửa.</summary>
    public const int RecentDays = 35;

    /// <summary>Đọc bảng theo phạm vi người xem (BR-53). Mặc định không có dòng sổ cũ (BR-152a).</summary>
    public IQueryable<SalesCube> Query(UserScope s, bool includeLegacy = false) =>
        scope.ByRep(s, db.SalesCubes.AsNoTracking()).Where(c => includeLegacy || !c.IsLegacy);

    /// <summary>
    /// Ngày cần tính lại cho đêm <paramref name="today"/>: các ngày có phiếu thêm hoặc sửa từ <paramref name="sinceUtc"/> (null là lần đầu: mọi ngày có phiếu)
    /// và <see cref="RecentDays"/> ngày gần nhất. Chỉ ngày trước hôm nay (số đã bán tính đến hết hôm qua, BR-222).
    /// </summary>
    public async Task<IReadOnlyCollection<DateOnly>> FindDirtyDaysAsync(DateTime? sinceUtc, DateOnly today, CancellationToken ct = default)
    {
        var visits = db.Visits.AsNoTracking().Where(v => v.BusinessDate < today);
        if (sinceUtc is { } since) visits = visits.Where(v => v.UpdatedAtUtc >= since || v.ReceivedAtUtc >= since);
        var days = (await visits.Select(v => v.BusinessDate).Distinct().ToListAsync(ct)).ToHashSet();
        for (var d = today.AddDays(-RecentDays); d < today; d = d.AddDays(1)) days.Add(d);
        return days.Order().ToList();
    }

    /// <summary>Tính lại các ngày (dòng sổ cũ không đụng). Trả số dòng đã ghi.</summary>
    public async Task<int> RebuildDaysAsync(IReadOnlyCollection<DateOnly> days, CancellationToken ct = default)
    {
        var written = 0;
        foreach (var chunk in days.Distinct().Order().Chunk(31))
        {
            var (lo, hi) = (chunk[0], chunk[^1]);
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.SalesCubes.Where(c => !c.IsLegacy && chunk.Contains(c.Date)).ExecuteDeleteAsync(ct);
            var rows = await (from f in chain.Sales(UserScope.System)
                              where f.Date >= lo && f.Date <= hi && chunk.Contains(f.Date)
                              join o in db.Outlets on f.OutletId equals o.Id
                              group f by new { f.Date, f.RepId, f.ProductId, o.Type } into g
                              select new SalesCube
                              {
                                  Date = g.Key.Date, RepId = g.Key.RepId, ProductId = g.Key.ProductId, OutletType = g.Key.Type,
                                  Quantity = g.Sum(x => x.Qty), Revenue = g.Sum(x => x.Amount),
                                  OrderCount = g.Select(x => x.VisitId).Distinct().Count(), OutletCount = g.Select(x => x.OutletId).Distinct().Count(),
                              }).ToListAsync(ct);
            db.SalesCubes.AddRange(rows);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            foreach (var r in rows) db.Entry(r).State = EntityState.Detached;
            written += rows.Count;
        }
        return written;
    }

    /// <summary>
    /// Ghi lại toàn bộ dòng sổ cũ từ <see cref="LegacyMonthlySale"/> (BR-152a): theo tháng × chuyên viên đang phụ trách điểm × sản phẩm × loại điểm.
    /// Điểm chưa có người phụ trách thì bỏ. Bảng nhỏ nên mỗi đêm ghi lại cả, không cần dấu lô nhập.
    /// </summary>
    public async Task<int> RebuildLegacyAsync(CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await db.SalesCubes.Where(c => c.IsLegacy).ExecuteDeleteAsync(ct);
        var rows = await (from l in db.LegacyMonthlySales
                          where l.Outlet.AssignedRepId != null && l.Quantity > 0
                          group l by new { l.Month, Rep = l.Outlet.AssignedRepId!.Value, l.ProductId, l.Outlet.Type } into g
                          select new SalesCube
                          {
                              Date = g.Key.Month, RepId = g.Key.Rep, ProductId = g.Key.ProductId, OutletType = g.Key.Type, IsLegacy = true,
                              Quantity = g.Sum(x => x.Quantity), OrderCount = g.Sum(x => x.VisitCount), OutletCount = g.Select(x => x.OutletId).Distinct().Count(),
                          }).ToListAsync(ct);
        db.SalesCubes.AddRange(rows);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        foreach (var r in rows) db.Entry(r).State = EntityState.Detached;
        log.LogInformation("Bảng tổng hợp: {Count} dòng sổ cũ", rows.Count);
        return rows.Count;
    }
}
