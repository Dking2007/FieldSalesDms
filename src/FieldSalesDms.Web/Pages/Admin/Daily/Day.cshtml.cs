using System.Globalization;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Daily;

/// <summary>Số liệu trong ngày (A38, BR-195), tab đầu của mục Số liệu ngày: chọn ngày, lọc phân hiệu, dòng thời gian từng chuyên viên; Xuất Excel.</summary>
[HasPermission(Perm.ReportsView)]
public class DayModel(DayActivityService activity, ScopeService scope, IClock clock) : PageModel
{
    /// <summary>Dòng thời gian 06:30–18:00; việc ngoài khoảng thì đặt sát mép.</summary>
    private const int FirstMinute = 390, LastMinute = 1080;

    [BindProperty(SupportsGet = true, Name = "ngay")] public string? Ngay { get; set; }
    [BindProperty(SupportsGet = true, Name = "ph")] public int? BranchId { get; set; }

    public DayView View { get; private set; } = null!;
    /// <summary>Ngày làm việc của tháng đang xem, tới hôm nay.</summary>
    public IReadOnlyList<DateOnly> Days { get; private set; } = [];

    public async Task OnGetAsync()
    {
        var s = await LoadAsync();
        ViewData[PageChrome.SubNav] = ReportModel.Tabs;
        var actions = new List<(string Title, string Icon, string Href)> { ("Xuất Excel", "dl", Link(excel: true)) };
        if (s.Role == AppRoles.Admin) actions.Add(("Trình chiếu", "tv", "/admin/truc-tiep/trinh-chieu"));
        ViewData[PageChrome.Actions] = actions;
        var first = new DateOnly(View.Day.Year, View.Day.Month, 1);
        var last = first.AddMonths(1).AddDays(-1);
        Days = [.. WorkCalendar.Days(first, last < View.Today ? last : View.Today).Union([View.Day]).Order()];
    }

    public async Task<IActionResult> OnGetExcelAsync()
    {
        await LoadAsync();
        var place = View.Branches.FirstOrDefault(b => b.Id == View.BranchId).Name ?? "toàn phạm vi";
        var bytes = ExcelExportService.Build(DayActivityService.ExcelTable(View), "Số liệu trong ngày", $"Ngày {View.Day:dd/MM/yyyy}, {place}" + (View.IsToday ? $", tính đến {View.NowLocal:HH:mm}" : ""));
        return File(bytes, ExcelStyle.ContentType, $"SoLieuNgay_{View.Day:yyyy-MM-dd}.xlsx");
    }

    private async Task<UserScope> LoadAsync()
    {
        var s = await scope.CurrentAsync();
        BranchId = BranchFilter.Resolve(Request, "ph", BranchId, s);
        var day = DateOnly.TryParseExact(Ngay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : clock.BusinessDate(clock.UtcNow);
        View = await activity.GetAsync(s, day, BranchId);
        return s;
    }

    public string Link(DateOnly? day = null, int? branch = -1, bool excel = false) =>
        $"/admin/so-lieu-ngay?ngay={day ?? View.Day:yyyy-MM-dd}&ph={BranchFilter.Arg(branch == -1 ? View.BranchId : branch)}" + (excel ? "&handler=Excel" : "");

    /// <summary>Vị trí trên dòng thời gian, phần trăm.</summary>
    public static string X(int minute) => (Math.Clamp(minute - FirstMinute, 0, LastMinute - FirstMinute) * 100.0 / (LastMinute - FirstMinute)).ToString("0.##", CultureInfo.InvariantCulture);
}
