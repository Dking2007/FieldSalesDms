using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Đọc bảng thật cho quét hồ sơ C8 (đối chiếu tháng) và C9 (bản có dấu), thay NoMonthEndStatusSource.</summary>
public sealed class MonthEndStatusSource(AppDbContext db) : IMonthEndStatusSource
{
    public async Task<IReadOnlyList<SettlementState>> SettlementsAsync(int year, int month, CancellationToken ct = default) =>
        await db.MonthlySettlements.AsNoTracking().Where(x => x.Year == year && x.Month == month)
            .Select(x => new SettlementState(x.RepId, x.Year, x.Month, x.Status, x.Id)).ToListAsync(ct);

    public async Task<IReadOnlySet<Guid>> SignedReportRepsAsync(int year, int month, CancellationToken ct = default) =>
        (await db.SignedReports.AsNoTracking().Where(r => r.Year == year && r.Month == month && r.Kind == SignedReportKind.MonthlySales && !r.IsDeleted)
            .Select(r => r.RepId).Distinct().ToListAsync(ct)).ToHashSet();
}

/// <summary>K12 (BR-115): số sổ sách cuối kỳ và số kiểm kê của đối chiếu tháng đã duyệt; chưa duyệt thì null (K12 chưa chấm). Thay NoStockAccuracySource của M6.</summary>
public sealed class SettlementStockAccuracySource(AppDbContext db) : IStockAccuracySource
{
    public async Task<IReadOnlyList<(int Book, int Counted)>?> GetApprovedLinesAsync(Guid repId, int year, int month, CancellationToken ct)
    {
        var id = await db.MonthlySettlements.AsNoTracking()
            .Where(x => x.RepId == repId && x.Year == year && x.Month == month && x.Status == SettlementStatus.Approved).Select(x => (int?)x.Id).FirstOrDefaultAsync(ct);
        if (id is null) return null;
        var lines = await db.MonthlySettlementLines.AsNoTracking().Where(l => l.MonthlySettlementId == id)
            .Select(l => new { l.BookClosing, l.Counted }).ToListAsync(ct);
        return lines.Select(l => (l.BookClosing, l.Counted)).ToList();
    }
}
