using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Services.Import;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public record LoadCounts(int Branches, int SalesAreas, int Distributors, int Products, int Reps, int Outlets, int DistributorOpeningStocks);
/// <summary>LockedReason null là nạp được.</summary>
public record LoadStep(ImportSlot Slot, int Count, string CountText, string? LockedReason);

/// <summary>Sáu bước nạp dữ liệu ban đầu, bước sau mở khi bước trước đã có dữ liệu (BR-184).</summary>
public class DataLoadService(AppDbContext db, ScopeService scope)
{
    public async Task<LoadCounts> CountsAsync(UserScope s) => new(
        await scope.Branches(s).CountAsync(), await scope.SalesAreas(s).CountAsync(), await scope.Distributors(s).CountAsync(), await db.Products.CountAsync(),
        await scope.Reps(s).CountAsync(), await scope.Outlets(s).CountAsync(),
        await db.DistributorOpeningStocks.Where(x => scope.Distributors(s).Any(d => d.Id == x.DistributorId)).Select(x => x.DistributorId).Distinct().CountAsync());

    /// <summary>Ngày có phiếu bán hàng đầu tiên trong phạm vi, null là chưa có phiếu nào (BR-183).</summary>
    public Task<DateOnly?> FirstVisitDayAsync(UserScope s) =>
        scope.ByRep(s, db.Visits).Where(v => !v.IsCancelled).MinAsync(v => (DateOnly?)v.BusinessDate);

    public static IReadOnlyList<LoadStep> Steps(LoadCounts c)
    {
        (int Count, string Text)[] counts =
        [
            (c.Branches, $"{c.Branches:N0} phân hiệu, {c.SalesAreas:N0} khu vực"), (c.Distributors, $"{c.Distributors:N0} nhà phân phối"), (c.Products, $"{c.Products:N0} sản phẩm"),
            (c.Reps, $"{c.Reps:N0} người"), (c.Outlets, $"{c.Outlets:N0} điểm bán"), (c.DistributorOpeningStocks, $"{c.DistributorOpeningStocks:N0} nhà phân phối"),
        ];
        var slots = ImportSlot.All.Where(x => x.No > 0).OrderBy(x => x.No).ToList();
        return slots.Select((slot, i) => new LoadStep(slot, counts[i].Count, counts[i].Text,
            i > 0 && counts[i - 1].Count == 0 ? $"Cần nạp {char.ToLower(slots[i - 1].Title[0])}{slots[i - 1].Title[1..]} trước." : null)).ToList();
    }

    /// <summary>Vì sao chưa nạp được loại này; null là nạp được.</summary>
    public async Task<string?> LockedReasonAsync(UserScope s, ImportSlot slot) => slot.No == 0 ? null : Steps(await CountsAsync(s))[slot.No - 1].LockedReason;
}

public record ReadinessItem(string Feature, bool Ready, string Message);

/// <summary>Có dữ liệu bao lâu thì phần nào dùng được (BR-183). Chưa đủ thì nói còn thiếu gì.</summary>
public static class DataReadiness
{
    private const int WeekDays = 7, YearDays = 364;

    /// <param name="firstDataDay">Ngày có phiếu bán hàng đầu tiên, null là chưa có phiếu nào.</param>
    public static IReadOnlyList<ReadinessItem> Evaluate(DateOnly? firstDataDay, DateOnly today)
    {
        const string week = "Kế hoạch so với thực tế", month = "KPI và đối chiếu tháng", year = "So cùng kỳ và mùa vụ";
        if (firstDataDay is not { } first) return new[] { week, month, year }.Select(f => new ReadinessItem(f, false, "Chưa có dữ liệu bán hàng.")).ToList();

        var days = today.DayNumber - first.DayNumber + 1;
        // Tháng trọn đầu tiên: bắt đầu từ ngày 1
        var fullMonthEnds = (first.Day == 1 ? first : first.AddDays(1 - first.Day).AddMonths(1)).AddMonths(1);
        return [NeedDays(week, WeekDays), new(month, today >= fullMonthEnds, today >= fullMonthEnds ? "Dùng được." : $"Dùng được từ {fullMonthEnds:dd/MM/yyyy}, khi đủ một tháng trọn."), NeedDays(year, YearDays)];

        ReadinessItem NeedDays(string feature, int need) => new(feature, days >= need, days >= need ? "Dùng được." : $"Còn thiếu {need - days} ngày dữ liệu.");
    }
}
