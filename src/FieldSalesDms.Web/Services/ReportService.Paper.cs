using System.Globalization;
using FieldSalesDms.Web.Data.Seed;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Cột sản phẩm của báo cáo mẫu giấy: tiêu đề là tên ngắn (BR-150).</summary>
public sealed record ProductColumn(int ProductId, string Header, string Name);

/// <summary>Chuyên viên trên đầu trang mẫu giấy. Code là mã dùng trong tên file (số điện thoại đăng nhập).</summary>
public sealed record PaperRep(Guid Id, string Name, string Code, string BranchName, string AreaText);

/// <summary>Một dòng (một ngày có phiếu đơn) của Báo cáo bán hàng tháng. Một sản phẩm có hai giá trong ngày thì MixedPrice, thành tiền ghi số.</summary>
public sealed record PaperSalesDay(DateOnly Date, string AreaText, int OutletsWithOrders, int Visits, IReadOnlyDictionary<int, int> QtyByProduct, decimal Amount,
    IReadOnlyDictionary<int, decimal> UnitPriceByProduct, bool MixedPrice);

/// <summary>Tình hình thị trường (BR-155): đếm ghi chú nhanh, lý do không bán; tối đa 3 dòng nhận xét.</summary>
public sealed record MarketSituation(IReadOnlyList<(string Text, int Count)> QuickNotes, IReadOnlyList<(string Reason, int Count)> NoSaleReasons, IReadOnlyList<string> RepLines);

public sealed record PaperSalesReport(PaperRep Rep, int Year, int Month, IReadOnlyList<ProductColumn> Columns, IReadOnlyList<PaperSalesDay> Days, MarketSituation Market, string CompanyName);

public sealed record PaperCustomerRow(string OutletName, string Commune, string Province, string? Phone, int CareCount, IReadOnlyDictionary<int, int> QtyByProduct);

public sealed record PaperCustomerList(PaperRep Rep, int Year, int Month, IReadOnlyList<ProductColumn> Columns, IReadOnlyList<PaperCustomerRow> Rows, string CompanyName);

/// <summary>Tình trạng bản có dấu của một chuyên viên trong tháng (A28).</summary>
public sealed record SignedStatusRow(Guid RepId, string RepName, string BranchName, SignedReport? Sales, SignedReport? Customers);

/// <summary>
/// Hai mẫu giấy quen thuộc (BR-150, 154, 155) và bản có dấu (BR-151). Số lấy từ phiếu đơn đã vào sổ, chưa hủy, theo ngày nghiệp vụ.
/// Chỉ người thấy được chuyên viên đó (ScopeService) mới lấy được; không thấy thì null.
/// </summary>
public partial class ReportService
{
    public const string TooManyNoteLines = "Tối đa 3 dòng nhận xét.";
    public const string BadScan = "Chỉ nhận ảnh JPG hoặc PNG, tối đa 2 MB.";
    public const int MaxScanBytes = 2 * 1024 * 1024;

    /// <summary>Người xem làm được việc của mẫu giấy với chuyên viên này: chính chuyên viên, hoặc người có quyền báo cáo thấy được người đó.</summary>
    public async Task<bool> CanUsePaperAsync(UserScope s, Guid repId) =>
        s.IsRep ? s.UserId == repId : s.Can(Perm.ReportsView) && await scope.Reps(s).AnyAsync(u => u.Id == repId);

    /// <summary>Mẫu đang dùng của một loại; chưa có hoặc hỏng thì mẫu mặc định.</summary>
    public async Task<ReportTemplateDefinition> GetTemplateAsync(string kind, CancellationToken ct = default) =>
        ReportTemplateDefinition.Parse(await db.ReportTemplates.AsNoTracking().Where(t => t.Kind == kind).Select(t => t.Definition).FirstOrDefaultAsync(ct))
        ?? DefaultReportTemplates.Of(kind);

    public async Task<string> CompanyNameAsync() => await settings.GetAsync("CompanyName") is { Length: > 0 } n ? n : ExcelExportService.CompanyName;

    private static (DateOnly From, DateOnly To) Month(int y, int m) => (new DateOnly(y, m, 1), MonthClose.LastDay(y, m));

    /// <summary>Cột sản phẩm (BR-150): sản phẩm có bán trong tháng cộng sản phẩm luôn hiện, theo SortOrder; tiêu đề là tên ngắn.</summary>
    private async Task<IReadOnlyList<ProductColumn>> ColumnsAsync(Guid repId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var sold = SalesQuery.ValidLines(db).Where(l => l.Visit.RepId == repId && l.Visit.BusinessDate >= from && l.Visit.BusinessDate <= to && l.Quantity > 0).Select(l => l.ProductId);
        return (await db.Products.AsNoTracking()
            .Where(p => sold.Contains(p.Id) || (p.ShowInReportAlways && p.Status != ProductStatus.Draft && p.Status != ProductStatus.Discontinued))
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Name).Select(p => new { p.Id, p.ShortName, p.Name }).ToListAsync(ct))
            .Select(p => new ProductColumn(p.Id, string.IsNullOrWhiteSpace(p.ShortName) ? p.Name : p.ShortName, p.Name)).ToList();
    }

    /// <summary>Tên khu vực bán hàng theo xã/phường, ưu tiên khu vực của phân hiệu chuyên viên (BR-153).</summary>
    private async Task<Dictionary<int, string>> AreaByCommuneAsync(IReadOnlyCollection<int> communeIds, int? branchId, CancellationToken ct) =>
        (await db.Set<SalesAreaCommune>().AsNoTracking().Where(x => communeIds.Contains(x.CommuneId) && x.SalesArea.IsActive)
            .Select(x => new { x.CommuneId, x.SalesArea.Name, x.SalesArea.BranchId, x.SalesArea.SortOrder }).ToListAsync(ct))
        .GroupBy(x => x.CommuneId).ToDictionary(g => g.Key, g => g.OrderBy(x => x.BranchId == branchId ? 0 : 1).ThenBy(x => x.SortOrder).First().Name);

    private async Task<PaperRep?> RepAsync(UserScope s, Guid repId, CancellationToken ct)
    {
        if (!await CanUsePaperAsync(s, repId)) return null;
        var u = await db.Users.AsNoTracking().Where(x => x.Id == repId).Select(x => new { x.FullName, x.PhoneNumber, x.BranchId, Branch = x.Branch != null ? x.Branch.Name : "" }).FirstOrDefaultAsync(ct);
        if (u is null) return null;
        var today = clock.BusinessDate(clock.UtcNow);
        var areas = await db.Set<SalesAreaAssignment>().AsNoTracking().Where(a => a.RepId == repId && (a.ToDate == null || a.ToDate >= today))
            .OrderBy(a => a.Role).Select(a => a.SalesArea.Name).ToListAsync(ct);
        return new PaperRep(repId, u.FullName, u.PhoneNumber ?? "", u.Branch, string.Join(" – ", areas));
    }

    private static string AreaText(IEnumerable<string> names)
    {
        var list = names.Distinct().ToList();
        return list.Count <= 2 ? string.Join(" – ", list) : $"{list[0]} – {list[1]} +{list.Count - 2}";
    }

    /// <summary>Báo cáo bán hàng tháng (BR-150): mỗi dòng một ngày có phiếu đơn; điểm rải = số điểm có đơn, lượt ghé = mọi phiếu (BR-154).</summary>
    public async Task<PaperSalesReport?> GetMonthlySalesReportAsync(UserScope s, Guid repId, int year, int month, CancellationToken ct = default)
    {
        if (await RepAsync(s, repId, ct) is not { } rep) return null;
        var (from, to) = Month(year, month);
        var visits = await SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => v.RepId == repId && v.BusinessDate >= from && v.BusinessDate <= to)
            .OrderBy(v => v.VisitedAtUtc)
            .Select(v => new
            {
                v.BusinessDate, v.OutletId, v.Outlet.CommuneId, Commune = v.Outlet.Commune.Name, v.Result,
                Lines = v.Lines.Select(l => new { l.ProductId, l.Quantity, l.UnitPrice, l.Amount }).ToList(),
            }).ToListAsync(ct);
        var branchId = await db.Users.Where(u => u.Id == repId).Select(u => u.BranchId).FirstOrDefaultAsync(ct);
        var areas = await AreaByCommuneAsync(visits.Select(v => v.CommuneId).Distinct().ToList(), branchId, ct);
        var days = visits.GroupBy(v => v.BusinessDate).OrderBy(g => g.Key).Select(g =>
        {
            var lines = g.Where(v => v.Result == VisitResult.Sold).SelectMany(v => v.Lines).ToList();
            var prices = lines.GroupBy(l => l.ProductId).ToDictionary(x => x.Key, x => x.Select(l => l.UnitPrice).Distinct().ToList());
            return new PaperSalesDay(g.Key, AreaText(g.Select(v => areas.GetValueOrDefault(v.CommuneId, v.Commune))),
                g.Where(v => v.Result == VisitResult.Sold && v.Lines.Any(l => l.Quantity > 0)).Select(v => v.OutletId).Distinct().Count(), g.Count(),
                lines.GroupBy(l => l.ProductId).ToDictionary(x => x.Key, x => x.Sum(l => l.Quantity)), lines.Sum(l => l.Amount),
                prices.Where(p => p.Value.Count == 1).ToDictionary(p => p.Key, p => p.Value[0]), prices.Any(p => p.Value.Count > 1));
        }).ToList();
        if (rep.AreaText.Length == 0) rep = rep with { AreaText = AreaText(days.SelectMany(d => d.AreaText.Split(" – ")).Where(a => a.Length > 0 && !a.Contains('+'))) };
        return new PaperSalesReport(rep, year, month, await ColumnsAsync(repId, from, to, ct), days, await MarketAsync(repId, from, to, ct), await CompanyNameAsync());
    }

    /// <summary>Tình hình thị trường của tháng (BR-155). Ghi chú nhanh đếm theo câu có trong ghi chú phiếu đơn (câu hỏi mở 6).</summary>
    public async Task<MarketSituation?> GetMarketSituationAsync(UserScope s, Guid repId, int year, int month, CancellationToken ct = default)
    {
        if (!await CanUsePaperAsync(s, repId)) return null;
        var (from, to) = Month(year, month);
        return await MarketAsync(repId, from, to, ct);
    }

    private async Task<MarketSituation> MarketAsync(Guid repId, DateOnly from, DateOnly to, CancellationToken ct)
    {
        var month = SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => v.RepId == repId && v.BusinessDate >= from && v.BusinessDate <= to);
        var notes = await month.Where(v => v.Note != null && v.Note != "").Select(v => v.Note!).ToListAsync(ct);
        var quick = await db.QuickNotes.AsNoTracking().Where(q => q.IsActive).OrderBy(q => q.SortOrder).Select(q => q.Text).ToListAsync(ct);
        var counted = quick.Select(q => (Text: q, Count: notes.Count(n => n.Contains(q, StringComparison.CurrentCultureIgnoreCase)))).Where(x => x.Count > 0)
            .OrderByDescending(x => x.Count).ToList();
        var reasons = (await month.Where(v => v.Result == VisitResult.NotSold && v.NoSaleReason != null).GroupBy(v => v.NoSaleReason!.Name)
            .Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct)).OrderByDescending(x => x.Count).Select(x => (x.Key, x.Count)).ToList();
        var lines = await db.MonthlyMarketNotes.AsNoTracking().Where(n => n.RepId == repId && n.Year == from.Year && n.Month == from.Month).Select(n => n.Lines).FirstOrDefaultAsync(ct);
        return new MarketSituation(counted, reasons, lines ?? []);
    }

    /// <summary>Lưu tối đa 3 dòng nhận xét thị trường (BR-155). Trả null khi xong, không thì câu báo.</summary>
    public async Task<string?> SaveMarketNotesAsync(UserScope s, Guid repId, int year, int month, IEnumerable<string?> lines, CancellationToken ct = default)
    {
        if (!await CanUsePaperAsync(s, repId)) throw new ForbiddenException("Bạn không xem được chuyên viên này.");
        var clean = lines.Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l!.Trim() is var t && t.Length > 200 ? t[..200] : l!.Trim()).ToList();
        if (clean.Count > MonthlyMarketNote.MaxLines) return TooManyNoteLines;
        var note = await db.MonthlyMarketNotes.FirstOrDefaultAsync(n => n.RepId == repId && n.Year == year && n.Month == month, ct);
        if (note is null) db.MonthlyMarketNotes.Add(note = new MonthlyMarketNote { RepId = repId, Year = year, Month = month });
        (note.Lines, note.UpdatedById, note.UpdatedAtUtc) = (clean, s.UserId, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>
    /// Danh sách khách hàng tháng (BR-150): điểm đang giao cho chuyên viên hoặc có phiếu đơn trong tháng, sắp theo khu vực rồi tên.
    /// Số lần chăm sóc = số phiếu đơn trong tháng, kể cả không bán.
    /// </summary>
    public async Task<PaperCustomerList?> GetCustomerListAsync(UserScope s, Guid repId, int year, int month, CancellationToken ct = default)
    {
        if (await RepAsync(s, repId, ct) is not { } rep) return null;
        var (from, to) = Month(year, month);
        var visits = await SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => v.RepId == repId && v.BusinessDate >= from && v.BusinessDate <= to)
            .Select(v => new { v.OutletId, v.Result, Lines = v.Lines.Select(l => new { l.ProductId, l.Quantity }).ToList() }).ToListAsync(ct);
        var visited = visits.Select(v => v.OutletId).Distinct().ToList();
        var outlets = await db.Outlets.AsNoTracking()
            .Where(o => visited.Contains(o.Id) || (o.AssignedRepId == repId && o.MergedIntoId == null && o.LifecycleStage != LifecycleStage.Closed && o.LifecycleStage != LifecycleStage.Archived))
            .Select(o => new { o.Id, o.Name, o.CommuneId, Commune = o.Commune.Name, Province = o.Commune.Province.Name, o.Phone }).ToListAsync(ct);
        var branchId = await db.Users.Where(u => u.Id == repId).Select(u => u.BranchId).FirstOrDefaultAsync(ct);
        var areas = await AreaByCommuneAsync(outlets.Select(o => o.CommuneId).Distinct().ToList(), branchId, ct);
        var vi = StringComparer.Create(Vi, false);
        var rows = outlets
            .OrderBy(o => areas.GetValueOrDefault(o.CommuneId, "￿"), vi).ThenBy(o => o.Name, vi)
            .Select(o =>
            {
                var mine = visits.Where(v => v.OutletId == o.Id).ToList();
                var qty = mine.Where(v => v.Result == VisitResult.Sold).SelectMany(v => v.Lines).GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
                return new PaperCustomerRow(o.Name, o.Commune, o.Province, o.Phone, mine.Count, qty);
            }).ToList();
        return new PaperCustomerList(rep, year, month, await ColumnsAsync(repId, from, to, ct), rows, await CompanyNameAsync());
    }

    /// <summary>
    /// Tải ảnh bản có dấu (BR-151): JPG hoặc PNG tối đa 2 MB; bản đang dùng cùng chuyên viên × tháng × loại bị xóa mềm. Trả null khi xong, không thì câu báo.
    /// </summary>
    public async Task<string?> UploadSignedAsync(UserScope s, Guid repId, int year, int month, SignedReportKind kind, Stream content, long length, CancellationToken ct = default)
    {
        if (!await CanUsePaperAsync(s, repId)) throw new ForbiddenException("Bạn không xem được chuyên viên này.");
        if (length <= 0 || length > MaxScanBytes) return BadScan;
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        if (buffer.Length > MaxScanBytes) return BadScan;
        if (!ImageProbe.TryRead(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), out var type, out _, out _) || type is not ("image/jpeg" or "image/png")) return BadScan;
        buffer.Position = 0;
        string path;
        try { path = await uploads.SaveImageAsync(buffer, UploadService.SignedReportsFolder); }
        catch (ArgumentException) { return BadScan; }

        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var now = clock.UtcNow;
        foreach (var old in await db.SignedReports.Where(r => r.RepId == repId && r.Year == year && r.Month == month && r.Kind == kind && !r.IsDeleted).ToListAsync(ct))
            (old.IsDeleted, old.DeletedAtUtc, old.DeletedById) = (true, now, s.UserId);
        await db.SaveChangesAsync(ct);
        db.SignedReports.Add(new SignedReport { RepId = repId, Year = year, Month = month, Kind = kind, ScanPath = path, UploadedById = s.UserId, UploadedAtUtc = now });
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return null;
    }

    /// <summary>Bản có dấu đang dùng của các chuyên viên làm việc trong tháng, trong phạm vi người xem (A28: "Đã có bản dấu x / n người").</summary>
    public async Task<IReadOnlyList<SignedStatusRow>> SignedStatusAsync(UserScope s, int year, int month, int? branchId = null, CancellationToken ct = default)
    {
        var (from, to) = Month(year, month);
        var reps = scope.Reps(s).Where(u => (u.StartDate == null || u.StartDate <= to) && (u.EndDate == null || u.EndDate >= from));
        if (branchId is { } b) reps = reps.Where(u => u.BranchId == b);
        var list = await reps.Select(u => new { u.Id, u.FullName, Branch = u.Branch != null ? u.Branch.Name : "" }).ToListAsync(ct);
        var ids = list.Select(r => r.Id).ToList();
        var signed = await db.SignedReports.AsNoTracking().Where(r => ids.Contains(r.RepId) && r.Year == year && r.Month == month && !r.IsDeleted).ToListAsync(ct);
        var vi = StringComparer.Create(Vi, false);
        return list.OrderBy(r => r.Branch, vi).ThenBy(r => r.FullName, vi)
            .Select(r => new SignedStatusRow(r.Id, r.FullName, r.Branch, signed.FirstOrDefault(x => x.RepId == r.Id && x.Kind == SignedReportKind.MonthlySales),
                signed.FirstOrDefault(x => x.RepId == r.Id && x.Kind == SignedReportKind.CustomerList))).ToList();
    }

    /// <summary>Đường dẫn thật của ảnh bản có dấu nếu người xem thấy được chuyên viên đó; không thì null.</summary>
    public async Task<string?> SignedScanFileAsync(UserScope s, int id, CancellationToken ct = default)
    {
        var r = await db.SignedReports.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (r is null || !await CanUsePaperAsync(s, r.RepId)) return null;
        return uploads.ResolvePrivate(r.ScanPath);
    }
}
