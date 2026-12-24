using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Một dòng trong form kiểm kê: tồn sổ sách lúc mở form, số đã đếm (khi đã nộp).</summary>
public sealed record CountFormLine(int ProductId, string ProductName, int BookQuantity, int? CountedQuantity);

/// <summary>Form kiểm kê cuối tháng (F14). Submitted có giá trị khi đã nộp; trước ngày mở thì CanSubmit = false.</summary>
public sealed record CountForm(int Year, int Month, DateOnly Opens, DateOnly Deadline, bool CanSubmit, bool IsLate, StockCount? Submitted, IReadOnlyList<CountFormLine> Lines);

/// <summary>
/// Cuối tháng của chuyên viên. Phần này: kiểm kê cuối tháng (BR-72). Đối chiếu tháng (BR-73) ở SettlementService.Monthly.cs.
/// </summary>
public partial class SettlementService(AppDbContext db, StockService stock, SettingService settings, PhotoService photos, IClock clock,
    ScopeService scope, ComplianceService compliance, KpiService kpi, IAuditContext audit)
{
    public const string NeedSignature = "Cần ký tay trước khi nộp kiểm kê.";
    public const string BookChanged = "Số sổ sách vừa đổi do có phiếu mới, kiểm lại các dòng tô vàng.";
    public const string BadQuantity = "Số đếm được không được âm.";

    public static string NotOpenYet(DateOnly opens) => $"Chưa tới ngày kiểm kê (từ {opens:dd/MM})";
    public static string AlreadySubmitted(int year, int month) => $"Đã nộp kiểm kê tháng {month:00}/{year}.";

    /// <summary>
    /// Cửa sổ kiểm kê (BR-72): mở từ ngày làm việc cuối của tháng (theo WorkingWeekdays), hạn hết ngày StockCountDeadlineDay của tháng sau.
    /// Sau hạn vẫn nộp được, ghi là nộp trễ.
    /// </summary>
    public async Task<(DateOnly Opens, DateOnly Deadline)> GetCountWindowAsync(int year, int month)
    {
        var weekdays = await settings.GetWeekdaysAsync();
        var opens = MonthClose.LastDay(year, month);
        while (!weekdays.Contains(opens.DayOfWeek) && opens.Day > 1) opens = opens.AddDays(-1);
        var day = Math.Clamp(await settings.GetIntAsync("StockCountDeadlineDay", 2), 1, 28);
        return (opens, new DateOnly(year, month, 1).AddMonths(1).AddDays(day - 1));
    }

    /// <summary>Tháng mặc định của màn kiểm kê: tháng trước nếu chưa nộp mà còn trong hạn, không thì tháng này.</summary>
    public async Task<(int Year, int Month)> DefaultCountMonthAsync(Guid repId)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        var prev = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
        var (_, deadline) = await GetCountWindowAsync(prev.Year, prev.Month);
        var done = await db.StockCounts.AnyAsync(c => c.RepId == repId && c.Year == prev.Year && c.Month == prev.Month);
        return !done && today <= deadline ? (prev.Year, prev.Month) : (today.Year, today.Month);
    }

    /// <summary>
    /// Form kiểm kê (BR-72): mỗi sản phẩm còn tồn hoặc có phát sinh trong tháng, BookQuantity = hàng trên tay lúc mở form (BR-21).
    /// Đã nộp thì trả số đã nộp.
    /// </summary>
    public async Task<CountForm> GetCountFormAsync(Guid repId, int year, int month, CancellationToken ct = default)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        var (opens, deadline) = await GetCountWindowAsync(year, month);
        var submitted = await db.StockCounts.AsNoTracking().Include(c => c.Lines).ThenInclude(l => l.Product)
            .FirstOrDefaultAsync(c => c.RepId == repId && c.Year == year && c.Month == month, ct);
        if (submitted is not null)
            return new CountForm(year, month, opens, deadline, false, submitted.IsLate, submitted,
                submitted.Lines.OrderBy(l => l.Product.Name).Select(l => new CountFormLine(l.ProductId, l.Product.Name, l.BookQuantity, l.CountedQuantity)).ToList());

        var book = await BookAsync(repId, year, month, ct);
        var names = await db.Products.AsNoTracking().Where(p => book.Keys.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name, ct);
        var lines = book.OrderBy(b => names.GetValueOrDefault(b.Key, ""), StringComparer.Create(new System.Globalization.CultureInfo("vi-VN"), false))
            .Select(b => new CountFormLine(b.Key, names.GetValueOrDefault(b.Key, ""), b.Value, null)).ToList();
        return new CountForm(year, month, opens, deadline, today >= opens, today > deadline, null, lines);
    }

    /// <summary>Tồn sổ sách hiện tại của các sản phẩm cần kiểm: còn tồn hoặc có phát sinh trong tháng (kể cả về 0).</summary>
    private async Task<Dictionary<int, int>> BookAsync(Guid repId, int year, int month, CancellationToken ct)
    {
        var (from, to) = (new DateOnly(year, month, 1), MonthClose.LastDay(year, month));
        var onHand = await stock.GetOnHandAsync(repId);
        var moved = await stock.Movements().Where(m => m.RepId == repId && m.BusinessDate >= from && m.BusinessDate <= to).Select(m => m.ProductId).Distinct().ToListAsync(ct);
        var all = onHand.Keys.Union(moved).ToDictionary(id => id, id => onHand.GetValueOrDefault(id));
        return all;
    }

    /// <summary>
    /// Nộp kiểm kê (BR-72) trong khóa theo chuyên viên (BR-200): tính lại sổ, khác số đã hiện (shownBook) thì không lưu và báo dòng đổi.
    /// Trước ngày mở thì từ chối; sau hạn vẫn nhận, IsLate = true (C7 vẫn biết là trễ). Chưa ký thì từ chối.
    /// Trả (bản kiểm kê, null) hoặc (null, câu báo).
    /// </summary>
    public async Task<(StockCount? Count, string? Error)> SubmitCountAsync(UserScope s, int year, int month, IReadOnlyDictionary<int, int> counted,
        IReadOnlyDictionary<int, int> shownBook, string? signaturePng, CancellationToken ct = default)
    {
        if (!s.IsRep) throw new ForbiddenException("Chỉ chuyên viên bán hàng nộp kiểm kê.");
        var repId = s.UserId;
        var today = clock.BusinessDate(clock.UtcNow);
        var (opens, deadline) = await GetCountWindowAsync(year, month);
        if (today < opens) return (null, NotOpenYet(opens));
        if (DayCloseService.ParsePng(signaturePng) is not { } png) return (null, NeedSignature);
        if (counted.Values.Any(q => q < 0)) return (null, BadQuantity);
        if (await db.StockCounts.AnyAsync(c => c.RepId == repId && c.Year == year && c.Month == month, ct)) return (null, AlreadySubmitted(year, month));

        var signature = await photos.SaveSignatureAsync(s, png, ct);
        if (!signature.Ok) return (null, signature.Error);

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await RepLock.AcquireAsync(db, repId);
        var book = await BookAsync(repId, year, month, ct);
        var keys = book.Keys.Union(shownBook.Keys).ToList();
        if (keys.Any(k => book.GetValueOrDefault(k) != shownBook.GetValueOrDefault(k))) return (null, BookChanged);
        if (await db.StockCounts.AnyAsync(c => c.RepId == repId && c.Year == year && c.Month == month, ct)) return (null, AlreadySubmitted(year, month));

        var now = clock.UtcNow;
        var count = new StockCount
        {
            RepId = repId, Year = year, Month = month, SubmittedAtUtc = now, BookAsOfUtc = now, SignaturePhotoId = signature.Value!.Id, IsLate = today > deadline,
        };
        foreach (var (productId, qty) in book)
            count.Lines.Add(new StockCountLine { ProductId = productId, BookQuantity = qty, CountedQuantity = counted.TryGetValue(productId, out var c) ? c : qty });
        db.StockCounts.Add(count);
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await CreateOrRefreshDraftAsync(repId, year, month, ct); // BR-73: có kiểm kê thì tự lập bản nháp đối chiếu tháng
        return (count, null);
    }
}
