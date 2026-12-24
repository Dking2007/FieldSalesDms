using System.Globalization;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Plans;

/// <summary>
/// Kế hoạch tuần văn phòng (A4, BR-15): lưới chuyên viên × ngày, trạng thái trình, so bản trình với bản hiện tại, xuất Excel.
/// Chỉ để tham chiếu: không duyệt (BR-13), không nhận xét (BR-220). Mọi vai trò văn phòng xem được trong phạm vi của mình (screens.md mục C).
/// </summary>
public class IndexModel(PlanService plans, ScopeService scope, IClock clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "phanHieu")] public int? BranchId { get; set; }

    public DateOnly Week { get; private set; }
    public PlanGrid Grid { get; private set; } = null!;
    public List<Branch> Branches { get; private set; } = [];
    public sealed record DetailView(PlanComparison Plan, bool CanExport);

    public DetailView? Detail { get; private set; }
    public bool CanExport { get; private set; }

    public async Task OnGetAsync([FromQuery(Name = "tuan")] string? tuan, [FromQuery(Name = "ke-hoach")] int? planId)
    {
        var s = await scope.CurrentAsync();
        await LoadAsync(s, tuan);
        if (planId is { } id && await plans.CompareAsync(s, id) is { } cmp) Detail = new(cmp, CanExport);
    }

    /// <summary>Bảng chi tiết bên phải: từng ngày Bản trình | Hiện tại. Kế hoạch ngoài phạm vi trả 404 như không tồn tại (BR-53).</summary>
    public async Task<IActionResult> OnGetDetailAsync(int planId)
    {
        var s = await scope.CurrentAsync();
        return await plans.CompareAsync(s, planId) is { } cmp ? Partial("_PlanDetail", new DetailView(cmp, s.Can(Perm.ReportsView))) : NotFound();
    }

    /// <summary>Xuất Excel (BR-15): cả lưới đang xem (mỗi chuyên viên một dòng), hoặc một chuyên viên (mỗi ngày một dòng, kèm nơi đi lúc trình nếu đã đổi).</summary>
    public async Task<IActionResult> OnGetExportAsync([FromQuery(Name = "tuan")] string? tuan, [FromQuery(Name = "chuyenVien")] Guid? repId)
    {
        var s = await scope.CurrentAsync();
        if (!s.Can(Perm.ReportsView)) return Forbid();
        await LoadAsync(s, tuan, narrower: repId is not null);
        var no = WeekMath.IsoWeek(Week);
        string[] days = [.. WeekMath.WorkDays(Week).Select(WeekMath.DayLabel)];
        if (repId is { } id)
        {
            if (Grid.Rows.FirstOrDefault(r => r.RepId == id) is not { } row) return NotFound();
            var data = row.Cells.Select(c => new object?[] { WeekMath.DayLabel(c.Date), Cell(row, c), c.OutletCount, c.SubmittedLabel is { } sl ? "Lúc trình: " + sl : null });
            return File(ExcelExportService.Table("Kế hoạch tuần", ["Ngày", "Nơi đi", "Số điểm bán", "Đã đổi sau khi trình"], data),
                ExcelStyle.ContentType, $"KeHoachTuan{no}_{FileName(row.RepName)}.xlsx");
        }
        var all = Grid.Rows.Select(r => (object?[])[r.RepName, r.BranchName, r.Phone is null ? null : PhoneNumber.Format(r.Phone), .. r.Cells.Select(c => (object?)Cell(r, c)), r.TotalVisits, Status(r)]);
        return File(ExcelExportService.Table("Kế hoạch tuần", ["Chuyên viên", "Phân hiệu", "Điện thoại", .. days, "Tổng lượt ghé", "Trạng thái"], all),
            ExcelStyle.ContentType, $"KeHoachTuan{no}_{Week:yyyy-MM-dd}.xlsx");
    }

    private static string Cell(PlanGridRow r, GridCell c) => r.PlanId is null ? "Chưa có kế hoạch"
        : c.DayType == PlanDayType.Field && c.OutletCount > 0 ? $"{c.Label} ({c.OutletCount} điểm)" : c.Label;

    private static string FileName(string name) => string.Concat(TextSearch.Fold(name).Split(' ').Select(w => w.Length > 0 ? char.ToUpperInvariant(w[0]) + w[1..] : w));

    private async Task LoadAsync(UserScope s, string? tuan, bool narrower = false)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        Week = DateOnly.TryParseExact(tuan, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var w) ? WeekMath.WeekStartOf(w) : WeekMath.DefaultPlanningWeek(today);
        Branches = await scope.Branches(s).Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();
        BranchId = BranchFilter.Resolve(Request, "phanHieu", BranchId, s, narrower);
        if (BranchId is { } b && Branches.All(x => x.Id != b)) BranchId = null;
        Grid = await plans.GetWeekGridAsync(s, Week, BranchId);
        CanExport = s.Can(Perm.ReportsView);
    }

    /// <summary>"Chưa lập", "Chưa trình", "Đã trình Chủ nhật 20:30", "Trình trễ, Thứ Hai 07:10".</summary>
    public string Status(PlanGridRow r) => r.Status switch
    {
        null => "Chưa lập",
        PlanStatus.Draft => "Chưa trình",
        _ when r.IsLate => $"Trình trễ, {PlanService.When(clock, r.SubmittedAtUtc!.Value)}",
        _ => $"Đã trình {PlanService.When(clock, r.SubmittedAtUtc!.Value)}",
    };

    public string Link(DateOnly? week = null, int? branch = -1, int? planId = null)
    {
        var q = new List<string> { "tuan=" + (week ?? Week).ToString("yyyy-MM-dd") };
        q.Add("phanHieu=" + BranchFilter.Arg(branch == -1 ? BranchId : branch));
        if (planId is { } p) q.Add("ke-hoach=" + p);
        return "/admin/ke-hoach?" + string.Join("&", q);
    }
}
