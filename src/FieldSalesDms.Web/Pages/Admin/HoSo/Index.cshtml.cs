using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.HoSo;

/// <summary>
/// Hồ sơ cần xử lý (A20 + A21 + A15, BR-70, BR-71): quét chứng từ thiếu trong kỳ, gửi yêu cầu bổ sung hàng loạt, xem và đóng hoặc trả lại phần chuyên viên đã bổ sung,
/// bảng theo phân hiệu. Bộ phận tổng hợp làm; Giám sát, Trưởng phòng xem (quyền báo cáo) trong phạm vi ScopeService.
/// </summary>
public class IndexModel(ComplianceService compliance, ScopeService scope, AppDbContext db, IClock clock) : PageModel
{
    public const int GridMaxDays = 31;
    /// <summary>Số dòng hồ sơ hiện một lần; nhiều hơn thì lọc theo người hoặc loại.</summary>
    public const int ListMax = 150;

    public sealed record Tab(string Slug, string Title);
    public static readonly Tab[] Tabs = [new("thieu", "Còn thiếu"), new("da-yeu-cau", "Đã yêu cầu"), new("qua-han", "Quá hạn"), new("phan-hieu", "Theo phân hiệu")];

    public sealed record GridRow(Guid RepId, string RepName, string BranchName, int Count, IReadOnlyDictionary<DateOnly, ComplianceSeverity> Days, int Other);
    public sealed record BranchRow(string Name, IReadOnlyDictionary<ComplianceIssue, int> Counts, int Reps, int CleanReps, (int Approved, int Total)? Settlement);
    public sealed record RequestView(SupplementRow Row, bool CanManage, string? Error, string? Note);

    [BindProperty(SupportsGet = true, Name = "tab")] public string? TabSlug { get; set; }
    [BindProperty(SupportsGet = true, Name = "ky")] public string? Ky { get; set; }
    [BindProperty(SupportsGet = true, Name = "ngay")] public string? Ngay { get; set; }
    [BindProperty(SupportsGet = true, Name = "phanHieu")] public int? BranchId { get; set; }
    [BindProperty(SupportsGet = true, Name = "nguoi")] public Guid? RepId { get; set; }
    [BindProperty(SupportsGet = true, Name = "loai")] public ComplianceIssue? Issue { get; set; }
    /// <summary>Lọc theo mức: "thieu" (thiếu hẳn) hoặc "xem-lai" (cần xem lại).</summary>
    [BindProperty(SupportsGet = true, Name = "muc")] public string? Level { get; set; }
    /// <summary>Lọc ở tab Đã yêu cầu: cho (Đang chờ), da-bo-sung, da-dong, tat-ca.</summary>
    [BindProperty(SupportsGet = true, Name = "loc")] public string? Filter { get; set; }

    public string Current => Tabs.Any(t => t.Slug == TabSlug) ? TabSlug! : "thieu";
    public Period Period { get; private set; } = null!;
    public DateOnly Today { get; private set; }
    public bool CanManage { get; private set; }
    public List<Branch> Branches { get; private set; } = [];
    public IReadOnlyList<ComplianceItem> All { get; private set; } = [];
    public IReadOnlyList<ComplianceItem> Items { get; private set; } = [];
    /// <summary>Ảnh của phiếu đơn, phiếu nhận trong các dòng đang hiện, khóa là EntityType + EntityId.</summary>
    public IReadOnlyDictionary<string, Guid> Photos { get; private set; } = new Dictionary<string, Guid>();
    public IReadOnlyList<DateOnly> GridDays { get; private set; } = [];
    public IReadOnlyList<GridRow> Grid { get; private set; } = [];
    public int RepsTotal { get; private set; }
    public int MissingCount { get; private set; }
    public int ReviewCount { get; private set; }
    public int RequestedCount { get; private set; }
    public int OverdueCount { get; private set; }
    public IReadOnlyList<SupplementRow> Requests { get; private set; } = [];
    public RequestView? Selected { get; private set; }
    public IReadOnlyList<BranchRow> BranchRows { get; private set; } = [];
    public (int Year, int Month) SettlementMonth { get; private set; }
    public string? Done { get; private set; }
    public string? Error { get; private set; }
    public DateOnly DefaultDue { get; private set; }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        var s = await scope.CurrentAsync();
        if (!CanView(s)) return Forbid();
        await LoadAsync(s, id);
        return Page();
    }

    /// <summary>Gửi yêu cầu bổ sung cho các dòng đã chọn (BR-71).</summary>
    public async Task<IActionResult> OnPostRequestAsync(string[] pick, string? loiNhan, DateOnly? han)
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.ComplianceManage)) return Forbid();
        var refs = pick.Select(ComplianceItemRef.Parse).OfType<ComplianceItemRef>().ToList();
        if (refs.Count == 0) Error = ComplianceService.NothingSelected;
        else
        {
            try
            {
                var made = await compliance.CreateRequestsAsync(s, refs, loiNhan, han);
                Done = made.Count == 0 ? "Các dòng đã chọn đều đã có yêu cầu đang mở."
                    : $"Đã gửi {made.Count} yêu cầu cho {made.Select(r => r.RepId).Distinct().Count()} người, hạn bổ sung {made[0].DueDate:dd/MM}.";
            }
            catch (ArgumentException e) { Error = e.Message; }
        }
        await LoadAsync(s, null);
        return Page();
    }

    /// <summary>Phần bổ sung đạt: đóng yêu cầu.</summary>
    public async Task<IActionResult> OnPostCloseAsync(int id)
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.ComplianceManage)) return Forbid();
        var error = await compliance.CloseAsync(s, id);
        Done = error is null ? "Đã đóng yêu cầu." : null;
        await LoadAsync(s, id);
        if (error is not null && Selected is { } sel) Selected = sel with { Error = error };
        return Page();
    }

    /// <summary>Phần bổ sung chưa đạt: trả lại, bắt buộc lý do.</summary>
    public async Task<IActionResult> OnPostReturnAsync(int id, string? lyDo)
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.ComplianceManage)) return Forbid();
        var error = await compliance.ReturnAsync(s, id, lyDo);
        Done = error is null ? "Đã trả lại, chuyên viên sẽ thấy lý do." : null;
        await LoadAsync(s, id);
        if (error is not null && Selected is { } sel) Selected = sel with { Error = error, Note = lyDo };
        return Page();
    }

    private static bool CanView(UserScope s) => s.Can(Perm.ComplianceManage) || s.Can(Perm.ReportsView);

    /// <summary>Đường dẫn giữ các bộ lọc đang chọn, thay vài tham số.</summary>
    public string Link(string? tab = null, Guid? rep = null, bool clearRep = false, string? level = null, bool clearLevel = false, ComplianceIssue? issue = null,
        bool clearIssue = false, string? filter = null, int? id = null)
    {
        var q = new List<string> { $"tab={tab ?? Current}" };
        if (Ky is not null) q.Add($"ky={Uri.EscapeDataString(Ky)}");
        if (Ngay is not null) q.Add($"ngay={Uri.EscapeDataString(Ngay)}");
        q.Add("phanHieu=" + BranchFilter.Arg(BranchId));
        if (!clearRep && (rep ?? RepId) is { } r) q.Add($"nguoi={r}");
        if (!clearLevel && (level ?? Level) is { } l) q.Add($"muc={l}");
        if (!clearIssue && (issue ?? Issue) is { } i) q.Add($"loai={i}");
        if ((filter ?? Filter) is { } f) q.Add($"loc={f}");
        if (id is { } x) q.Add($"id={x}");
        return "/admin/ho-so?" + string.Join("&", q);
    }

    private async Task LoadAsync(UserScope s, int? id)
    {
        BranchId = BranchFilter.Resolve(Request, "phanHieu", BranchId, s, RepId is not null);
        Today = clock.BusinessDate(clock.UtcNow);
        Period = Period.Parse(Ky, Ngay, Today);
        ViewData[PageChrome.Period] = Period;
        CanManage = s.Can(Perm.ComplianceManage);
        DefaultDue = await compliance.DefaultDueAsync();
        Branches = await scope.Branches(s).Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();
        var to = Period.To < Today ? Period.To : Today;

        var reps = scope.Reps(s).Where(u => u.Status == AccountStatus.Active);
        if (BranchId is { } bid) reps = reps.Where(u => u.BranchId == bid);
        RepsTotal = await reps.CountAsync();

        All = Period.From > Today ? [] : await compliance.ScanAsync(s, new ComplianceQuery(Period.From, to, BranchId));
        MissingCount = All.Count(i => i.Severity == ComplianceSeverity.Missing);
        ReviewCount = All.Count(i => i.Severity == ComplianceSeverity.Review);
        var requests = await compliance.ListRequestsAsync(s, SupplementFilter.All, BranchId);
        RequestedCount = requests.Count(r => SupplementRequest.IsActive(r.Status));
        OverdueCount = requests.Count(r => r.IsOverdue);

        switch (Current)
        {
            case "thieu":
                LoadMissing(Period.From, to);
                await LoadPhotosAsync(s);
                break;
            case "da-yeu-cau" or "qua-han":
                var f = Current == "qua-han" ? SupplementFilter.Overdue : Filter switch
                {
                    "da-bo-sung" => SupplementFilter.Responded,
                    "da-dong" => SupplementFilter.Closed,
                    "tat-ca" => SupplementFilter.All,
                    _ => SupplementFilter.Waiting,
                };
                Requests = f == SupplementFilter.All ? requests : await compliance.ListRequestsAsync(s, f, BranchId);
                var pick = id is { } i ? Requests.FirstOrDefault(r => r.Id == i) ?? await compliance.GetRequestAsync(s, i) : Requests.FirstOrDefault();
                Selected = pick is null ? null : new RequestView(pick, CanManage, null, null);
                break;
            case "phan-hieu":
                await LoadBranchesAsync(s, to);
                break;
        }
    }

    private void LoadMissing(DateOnly from, DateOnly to)
    {
        var start = to.DayNumber - from.DayNumber + 1 > GridMaxDays ? to.AddDays(1 - GridMaxDays) : from;
        var days = new List<DateOnly>();
        for (var d = start; d <= to; d = d.AddDays(1)) if (WorkCalendar.IsWorkingDay(d)) days.Add(d);
        GridDays = days;
        var vi = StringComparer.Create(new System.Globalization.CultureInfo("vi-VN"), false);
        Grid = All.GroupBy(i => (i.RepId, i.RepName, i.BranchName))
            .Select(g => new GridRow(g.Key.RepId, g.Key.RepName, g.Key.BranchName, g.Count(),
                g.Where(i => i.Date is { } d && d >= start).GroupBy(i => i.Date!.Value)
                    .ToDictionary(x => x.Key, x => x.Any(i => i.Severity == ComplianceSeverity.Missing) ? ComplianceSeverity.Missing : ComplianceSeverity.Review),
                g.Count(i => i.Date is null || i.Date < start || !WorkCalendar.IsWorkingDay(i.Date.Value))))
            .OrderBy(r => r.BranchName, vi).ThenByDescending(r => r.Count).ThenBy(r => r.RepName, vi).ToList();

        IEnumerable<ComplianceItem> items = All;
        if (RepId is { } rep) items = items.Where(i => i.RepId == rep);
        if (Issue is { } issue) items = items.Where(i => i.Issue == issue);
        if (Level == "thieu") items = items.Where(i => i.Severity == ComplianceSeverity.Missing);
        else if (Level == "xem-lai") items = items.Where(i => i.Severity == ComplianceSeverity.Review);
        Items = items.ToList();
    }

    private async Task LoadPhotosAsync(UserScope s)
    {
        List<int> Ids(string type) => Items.Take(ListMax).Where(i => i.EntityType == type).Select(i => int.Parse(i.EntityId)).ToList();
        var (visits, receipts) = (Ids("Visit"), Ids("StockReceipt"));
        var photos = await scope.ByRep(s, db.Visits).Where(v => visits.Contains(v.Id) && v.PhotoId != null).ToDictionaryAsync(v => "Visit" + v.Id, v => v.PhotoId!.Value);
        foreach (var r in await scope.ByRep(s, db.StockReceipts).Where(r => receipts.Contains(r.Id)).Select(r => new { r.Id, r.DocumentPhotoId }).ToListAsync()) photos["StockReceipt" + r.Id] = r.DocumentPhotoId;
        Photos = photos;
    }

    private async Task LoadBranchesAsync(UserScope s, DateOnly to)
    {
        // Đối chiếu của tháng gần nhất đã hết trong kỳ (hoặc tháng trước kỳ)
        var last = to == MonthClose.LastDay(to.Year, to.Month) ? to : new DateOnly(to.Year, to.Month, 1).AddDays(-1);
        SettlementMonth = (last.Year, last.Month);
        var progress = await compliance.SettlementProgressAsync(s, last.Year, last.Month);
        var reps = await scope.Reps(s).Where(u => u.Status == AccountStatus.Active).Where(u => BranchId == null || u.BranchId == BranchId)
            .Select(u => new { u.Id, u.BranchId, Branch = u.Branch != null ? u.Branch.Name : "Chưa có phân hiệu" }).ToListAsync();
        var dirty = All.Where(i => i.Severity == ComplianceSeverity.Missing).Select(i => i.RepId).ToHashSet();
        var vi = StringComparer.Create(new System.Globalization.CultureInfo("vi-VN"), false);
        BranchRows = reps.GroupBy(r => (r.BranchId, r.Branch)).OrderBy(g => g.Key.Branch, vi).Select(g =>
        {
            var ids = g.Select(r => r.Id).ToHashSet();
            var counts = All.Where(i => ids.Contains(i.RepId)).GroupBy(i => i.Issue).ToDictionary(x => x.Key, x => x.Count());
            return new BranchRow(g.Key.Branch, counts, ids.Count, ids.Count(x => !dirty.Contains(x)),
                g.Key.BranchId is { } b && progress.TryGetValue(b, out var p) ? p : null);
        }).ToList();
    }

    /// <summary>Lớp màu ô bảng nhiệt theo số hồ sơ thiếu.</summary>
    public static string HeatOf(int n) => n switch { 0 => "hm0", <= 2 => "hm3", <= 5 => "hm2", _ => "hm1" };

    public static string CleanHeat(int pct) => pct switch { >= 90 => "hm5", >= 75 => "hm4", >= 50 => "hm3", _ => "hm1" };
}
