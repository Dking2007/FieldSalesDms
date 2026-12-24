using System.Globalization;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Một phiếu đơn trong Lịch sử của chuyên viên (F9).</summary>
public sealed record RepVisitItem(int Id, int OutletId, string OutletName, DateTime VisitedAtUtc, DateOnly BusinessDate, VisitResult Result, string? ReasonName,
    string LinesText, int Quantity, decimal Amount, EntryMode Mode, VisitStatus Status, bool IsCancelled)
{
    /// <summary>Nhãn tiếng Việt: kết quả (Có bán / Không bán / Đã hủy), cộng Nhập bù và Cần sửa khi có.</summary>
    public IReadOnlyList<(string Text, string Css)> Tags
    {
        get
        {
            var list = new List<(string, string)> { IsCancelled ? ("Đã hủy", "bad") : Result == VisitResult.Sold ? ("Có bán", "ok") : ("Không bán", "") };
            if (Mode == EntryMode.Backfilled) list.Add((VisitFlagLabels.Backfilled, "warn"));
            if (Status == VisitStatus.NeedsFix && !IsCancelled) list.Add((VisitFlagLabels.NeedsFix, "bad"));
            return list;
        }
    }
}

public sealed record VisitDetailLine(int ProductId, string Product, string Unit, int Quantity, decimal UnitPrice, decimal Amount);

/// <summary>Chi tiết một phiếu đơn cho chuyên viên (F9) và văn phòng (A3).</summary>
public sealed record VisitDetail(int Id, Guid ClientId, Guid RepId, string RepName, string BranchName, int OutletId, string OutletName, string? OutletAddress,
    DateTime StartedAtUtc, DateTime VisitedAtUtc, DateTime ReceivedAtUtc, DateOnly BusinessDate, VisitResult Result, int? NoSaleReasonId, string? ReasonName, string? Note,
    EntryMode Mode, VisitStatus Status, NeedsFixReason? FixReason, VisitFlags Flags, int? DistanceMeters, double? Latitude, double? Longitude, double? AccuracyMeters,
    Guid? PhotoId, bool IsCancelled, string? CancelReason, decimal TotalAmount, IReadOnlyList<VisitDetailLine> Lines, bool DayClosed)
{
    public string AuditKey => Visit.Key(ClientId);
}

public partial class VisitService
{
    /// <summary>Vị trí của phiếu bằng chữ: "Đúng chỗ, cách 35 m", "Xa điểm, 250 m", "Chưa có vị trí", "Nhập bù, không lấy vị trí".</summary>
    public static string LocationLabel(EntryMode mode, double? lat, int? distance, int radius) =>
        mode == EntryMode.Backfilled ? "Nhập bù, không lấy vị trí"
        : lat is null ? "Chưa có vị trí"
        : distance is not { } d ? "Có vị trí, điểm bán chưa có tọa độ"
        : d <= radius ? $"Đúng chỗ, cách {d.ToString("N0", Vi)} m"
        : $"Xa điểm, {FieldLinks.Distance(d)["cách ".Length..]}";

    /// <summary>Phiếu đơn của chính chuyên viên trong days ngày gần nhất (gồm hôm nay), mới nhất trước (F9).</summary>
    public async Task<IReadOnlyList<RepVisitItem>> RecentForRepAsync(UserScope s, int days = 7)
    {
        var from = clock.BusinessDate(clock.UtcNow).AddDays(1 - days);
        var rows = await Query(s).AsNoTracking().Where(v => v.RepId == s.UserId && v.BusinessDate >= from)
            .OrderByDescending(v => v.VisitedAtUtc).ThenByDescending(v => v.Id)
            .Select(v => new
            {
                v.Id, v.OutletId, Outlet = v.Outlet.Name, v.VisitedAtUtc, v.BusinessDate, v.Result, Reason = v.NoSaleReason != null ? v.NoSaleReason.Name : null,
                Lines = v.Lines.OrderBy(l => l.Product.SortOrder).Select(l => new { l.Product.Name, l.Quantity }).ToList(), v.TotalAmount, v.EntryMode, v.Status, v.IsCancelled,
            }).ToListAsync();
        return rows.Select(v => new RepVisitItem(v.Id, v.OutletId, v.Outlet, v.VisitedAtUtc, v.BusinessDate, v.Result, v.Reason,
            string.Join(", ", v.Lines.Select(l => $"{l.Name} {l.Quantity.ToString("N0", Vi)}")), v.Lines.Sum(l => l.Quantity), v.TotalAmount, v.EntryMode, v.Status, v.IsCancelled)).ToList();
    }

    /// <summary>Chi tiết phiếu trong phạm vi người xem (BR-50..53), null khi không thấy.</summary>
    public async Task<VisitDetail?> DetailAsync(UserScope s, int visitId)
    {
        var v = await Query(s).AsNoTracking().Where(x => x.Id == visitId)
            .Select(x => new
            {
                x.Id, x.ClientId, x.RepId, Rep = x.Rep.FullName, Branch = x.Rep.Branch != null ? x.Rep.Branch.Name : "", x.OutletId, Outlet = x.Outlet.Name,
                Address = x.Outlet.Address ?? x.Outlet.Commune.Name, x.StartedAtUtc, x.VisitedAtUtc, x.ReceivedAtUtc, x.BusinessDate, x.Result, x.NoSaleReasonId,
                Reason = x.NoSaleReason != null ? x.NoSaleReason.Name : null, x.Note, x.EntryMode, x.Status, x.NeedsFixReason, x.Flags, x.DistanceMeters,
                x.Latitude, x.Longitude, x.AccuracyMeters, x.PhotoId, x.IsCancelled, x.CancelReason, x.TotalAmount,
                Lines = x.Lines.OrderBy(l => l.Product.SortOrder).ThenBy(l => l.Product.Name)
                    .Select(l => new VisitDetailLine(l.ProductId, l.Product.Name, l.Product.Unit, l.Quantity, l.UnitPrice, l.Amount)).ToList(),
            }).FirstOrDefaultAsync();
        if (v is null) return null;
        return new VisitDetail(v.Id, v.ClientId, v.RepId, v.Rep, v.Branch, v.OutletId, v.Outlet, v.Address, v.StartedAtUtc, v.VisitedAtUtc, v.ReceivedAtUtc, v.BusinessDate,
            v.Result, v.NoSaleReasonId, v.Reason, v.Note, v.EntryMode, v.Status, v.NeedsFixReason, v.Flags, v.DistanceMeters, v.Latitude, v.Longitude, v.AccuracyMeters,
            v.PhotoId, v.IsCancelled, v.CancelReason, v.TotalAmount, v.Lines, await dayClose.IsClosedAsync(v.RepId, v.BusinessDate));
    }

    /// <summary>Nhãn ngày trong Lịch sử và Nhập bù: "Hôm nay", "Hôm qua, 15/12", "Hôm kia, 14/12", "Thứ Hai, 14/12".</summary>
    public static string DayLabel(DateOnly date, DateOnly today) => (today.DayNumber - date.DayNumber) switch
    {
        0 => "Hôm nay",
        1 => $"Hôm qua, {date.ToString("dd/MM", CultureInfo.InvariantCulture)}",
        2 => $"Hôm kia, {date.ToString("dd/MM", CultureInfo.InvariantCulture)}",
        _ => $"{WeekMath.DayLabel(date)}",
    };
}

/// <summary>Một dòng nhật ký sửa của phiếu đơn (A3): ai, lúc nào, làm gì, số cũ → mới, lý do.</summary>
public sealed record VisitHistoryItem(DateTime AtUtc, string? UserName, string Entity, AuditAction Action, string? OldValues, string? NewValues, string? Reason);

public partial class VisitService
{
    /// <summary>Nhật ký của phiếu và các dòng hàng (BR-61). Nơi gọi đã kiểm phạm vi qua DetailAsync.</summary>
    public async Task<IReadOnlyList<VisitHistoryItem>> HistoryAsync(VisitDetail v)
    {
        var lineKey = v.ClientId.ToString("N") + "/";
        return await db.AuditLogs.AsNoTracking()
            .Where(l => (l.Entity == nameof(Visit) && l.Key == v.AuditKey) || (l.Entity == nameof(VisitLine) && l.Key.StartsWith(lineKey)))
            .OrderBy(l => l.AtUtc).ThenBy(l => l.Id)
            .Select(l => new VisitHistoryItem(l.AtUtc, db.Users.Where(u => u.Id == l.UserId).Select(u => u.FullName).FirstOrDefault(), l.Entity, l.Action, l.OldValues, l.NewValues, l.Reason))
            .ToListAsync();
    }
}
