using System.Globalization;
using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public sealed record ClosingStockLine(int ProductId, string Name, int Quantity);

/// <summary>Tóm tắt một ngày của chuyên viên (BR-40): phiếu đơn, hàng nhận, hàng bán, doanh thu, tồn cuối ngày. Phiếu hủy không tính; phiếu "cần sửa" chưa tính vào bán.</summary>
public sealed record DayCloseSummary(DateOnly Date, int VisitCount, int SoldCount, int NotSoldCount, int ReceivedQty, int SoldQty, decimal Revenue,
    IReadOnlyList<ClosingStockLine> ClosingStock, int NeedsFixCount, bool IsClosed, DateTime? ClosedAt);

/// <summary>
/// Lệnh chốt ngày từ điện thoại. SignaturePngDataUrl: chữ ký tay dạng "data:image/png;base64,…". ClientPendingCount: số phiếu máy còn chưa gửi (BR-185).
/// </summary>
public sealed record DayCloseInput(DateOnly Date, string? SignaturePngDataUrl, int ClientPendingCount, double? Latitude, double? Longitude, double? AccuracyMeters);

/// <summary>Chốt ngày (BR-40, BR-41): tóm tắt, chữ ký, chặn khi còn phiếu chờ gửi hoặc cần sửa. Sau khi chốt chuyên viên không sửa chứng từ của ngày đó.</summary>
public class DayCloseService(AppDbContext db, StockService stock, PhotoService photos, LocationPingService pings, SettingService settings, IClock clock)
{
    public const string NeedSignature = "Cần ký tay trước khi chốt ngày";

    public Task<bool> IsClosedAsync(Guid repId, DateOnly date) => db.DayCloses.AnyAsync(d => d.RepId == repId && d.BusinessDate == date);

    /// <summary>Lần chốt của ngày date, null khi chưa chốt.</summary>
    public Task<DayClose?> FindAsync(Guid repId, DateOnly date) => db.DayCloses.AsNoTracking().FirstOrDefaultAsync(d => d.RepId == repId && d.BusinessDate == date);

    /// <summary>Null nếu chuyên viên còn sửa, hủy được chứng từ của ngày date; không thì câu báo (BR-41, BR-56).</summary>
    public async Task<string?> EnsureRepCanEditAsync(Guid repId, DateOnly date) =>
        await IsClosedAsync(repId, date) ? ClosedMessage(date) : null;

    public static string ClosedMessage(DateOnly date) => $"Ngày {date.ToString("dd/MM", CultureInfo.InvariantCulture)} đã chốt, không sửa hay hủy được.";

    public static string PendingMessage(int n) => $"Còn {n} phiếu chờ gửi. Có mạng để gửi xong rồi mới chốt được.";

    public static string NeedsFixMessage(int n) => $"Còn {n} phiếu cần sửa trước khi chốt";

    /// <summary>Tóm tắt ngày date của chuyên viên repId (BR-40). repId đã được nơi gọi kiểm phạm vi.</summary>
    public async Task<DayCloseSummary> GetSummaryAsync(Guid repId, DateOnly date)
    {
        var visits = db.Visits.AsNoTracking().Where(v => v.RepId == repId && v.BusinessDate == date && !v.IsCancelled);
        var counts = (await visits.GroupBy(v => 1).Select(g => new
        {
            All = g.Count(), Sold = g.Count(v => v.Result == VisitResult.Sold), NotSold = g.Count(v => v.Result == VisitResult.NotSold),
            Revenue = g.Where(v => v.Status == VisitStatus.Saved).Sum(v => v.TotalAmount),
            NeedsFix = g.Count(v => v.Status == VisitStatus.NeedsFix && v.NeedsFixReason == NeedsFixReason.InsufficientStock),
        }).ToListAsync()).SingleOrDefault();
        var soldQty = await visits.Where(v => v.Status == VisitStatus.Saved).SelectMany(v => v.Lines).SumAsync(l => (int?)l.Quantity) ?? 0;
        var received = await db.StockReceiptLines.AsNoTracking().Where(l => l.StockReceipt.RepId == repId && !l.StockReceipt.IsDeleted && l.StockReceipt.BusinessDate == date)
            .SumAsync(l => (int?)l.Quantity) ?? 0;
        var endOfDay = clock.StartOfDayUtc(date.AddDays(1)).AddTicks(-1);
        var onHand = (await stock.GetOnHandAsync(repId, endOfDay)).Where(x => x.Value != 0).ToDictionary();
        var ids = onHand.Keys.ToList();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).OrderBy(p => p.SortOrder).ThenBy(p => p.Name).Select(p => new { p.Id, p.Name }).ToListAsync();
        var closed = await FindAsync(repId, date);
        return new DayCloseSummary(date, counts?.All ?? 0, counts?.Sold ?? 0, counts?.NotSold ?? 0, received, soldQty, counts?.Revenue ?? 0,
            products.Select(p => new ClosingStockLine(p.Id, p.Name, onHand[p.Id])).ToList(), counts?.NeedsFix ?? 0, closed is not null, closed?.ClosedAtUtc);
    }

    /// <summary>
    /// Chuyên viên chốt ngày (BR-40, BR-185, BR-120). Kiểm lần lượt: ngày trong [hôm nay − BackfillMaxDays; hôm nay] → chưa chốt → máy không còn phiếu chờ gửi
    /// → không còn phiếu cần sửa vì thiếu tồn → có chữ ký. Lưu chữ ký, tóm tắt, chốt muộn (sau 23:59 của ngày đó), điểm vị trí nếu có GPS.
    /// Trả null khi chốt được, không thì câu báo.
    /// </summary>
    public async Task<string?> CloseAsync(UserScope s, DayCloseInput input)
    {
        if (!s.IsRep) throw new ForbiddenException("Chỉ chuyên viên bán hàng chốt ngày.");
        var repId = s.UserId;
        var now = clock.UtcNow;
        var today = clock.BusinessDate(now);
        var maxDays = await settings.GetIntAsync("BackfillMaxDays", 2);
        if (input.Date > today || input.Date < today.AddDays(-maxDays)) return $"Chỉ chốt được hôm nay và {maxDays} ngày trước.";
        if (await CheckAsync(repId, input) is { } early) return early;
        var png = ParsePng(input.SignaturePngDataUrl);
        if (png is null) return NeedSignature;
        var signature = await photos.SaveSignatureAsync(s, png);
        if (!signature.Ok) return signature.Error;

        await using var tx = await db.Database.BeginTransactionAsync();
        await RepLock.AcquireAsync(db, repId);
        if (await CheckAsync(repId, input) is { } late) return late; // phiếu vừa đến giữa lúc ký
        var summary = await GetSummaryAsync(repId, input.Date);
        var close = new DayClose
        {
            RepId = repId, BusinessDate = input.Date, ClosedAtUtc = now, IsLate = clock.BusinessDate(now) > input.Date, SignaturePhotoId = signature.Value!.Id,
            Summary = JsonSerializer.Serialize(summary with { IsClosed = true, ClosedAt = now }),
        };
        db.DayCloses.Add(close);
        await db.SaveChangesAsync();
        if (input.Latitude is { } lat && input.Longitude is { } lng) await pings.RecordAsync(repId, LocationSource.DayClose, lat, lng, input.AccuracyMeters, now, close.Id);
        await tx.CommitAsync();
        return null;
    }

    private async Task<string?> CheckAsync(Guid repId, DayCloseInput input)
    {
        if (await FindAsync(repId, input.Date) is { } done)
            return $"Ngày {input.Date.ToString("dd/MM", CultureInfo.InvariantCulture)} đã chốt lúc {clock.ToLocal(done.ClosedAtUtc):HH:mm}";
        if (input.ClientPendingCount > 0) return PendingMessage(input.ClientPendingCount);
        var fix = await db.Visits.CountAsync(v => v.RepId == repId && v.BusinessDate == input.Date && !v.IsCancelled
            && v.Status == VisitStatus.NeedsFix && v.NeedsFixReason == NeedsFixReason.InsufficientStock);
        return fix > 0 ? NeedsFixMessage(fix) : null;
    }

    /// <summary>Đọc "data:image/png;base64,…" thành byte; rỗng hoặc sai định dạng thì null.</summary>
    internal static byte[]? ParsePng(string? dataUrl)
    {
        const string prefix = "data:image/png;base64,";
        if (string.IsNullOrWhiteSpace(dataUrl) || !dataUrl.StartsWith(prefix, StringComparison.Ordinal)) return null;
        try
        {
            var bytes = Convert.FromBase64String(dataUrl[prefix.Length..]);
            return bytes.Length > 0 ? bytes : null;
        }
        catch (FormatException) { return null; }
    }
}
