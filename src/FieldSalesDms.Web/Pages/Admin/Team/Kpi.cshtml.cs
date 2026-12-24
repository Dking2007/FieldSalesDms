using System.Globalization;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Team;

/// <summary>A24 Xếp loại & KPI (BR-110, 113, 146): tab của Đội ngũ, quyền kpi.view. Chỉ đọc số đã lưu; không có nhận xét (BR-220), không giao việc (BR-219).</summary>
public class KpiModel(KpiReadService kpi, KpiAccess access, ScopeService scope, IClock clock) : PageModel
{
    [BindProperty(SupportsGet = true, Name = "thang")] public string? MonthQuery { get; set; }
    [BindProperty(SupportsGet = true, Name = "tab")] public string? Tab { get; set; }
    [BindProperty(SupportsGet = true, Name = "ph")] public int? BranchId { get; set; }
    [BindProperty(SupportsGet = true, Name = "xl")] public string? Grade { get; set; }

    public DateOnly Month { get; private set; }
    public bool IsYear => Tab == "nam";
    public MonthBoard Board { get; private set; } = null!;
    public YearBoard? Year { get; private set; }
    public List<(int Id, string Name)> Branches { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await LoadAsync();
        if (s is null) return Forbid();
        Year = IsYear ? await kpi.YearBoardAsync(s, Month.Year, BranchId) : null;
        ViewData[PageChrome.SubNav] = NavMenu.TeamTabs(s);
        return Page();
    }

    /// <summary>Xuất Excel đúng bảng đang xem (tháng hoặc năm).</summary>
    public async Task<IActionResult> OnGetExcelAsync()
    {
        var s = await LoadAsync();
        if (s is null) return Forbid();
        byte[] bytes;
        if (IsYear)
        {
            var y = await kpi.YearBoardAsync(s, Month.Year, BranchId);
            ReportColumn[] cols = [new("Chuyên viên", ColumnKind.Text), new("Phân hiệu", ColumnKind.Text), .. Enumerable.Range(1, 12).Select(m => new ReportColumn($"Tháng {m}", ColumnKind.Decimal)),
                new("Điểm năm", ColumnKind.Decimal)];
            var rows = y.Rows.Select(r => (object?[])[r.Name, r.Branch, .. r.Months.Select(m => (object?)m), r.YearScore]).ToList();
            bytes = ExcelExportService.Build(new ReportTable(cols, rows), "Xếp loại và KPI năm " + Month.Year, "Năm " + Month.Year);
        }
        else
        {
            ReportColumn[] cols = [new("Hạng", ColumnKind.Integer), new("Chuyên viên", ColumnKind.Text), new("Phân hiệu", ColumnKind.Text), new("Ngày làm việc", ColumnKind.Integer, Sum: true),
                new("Tổng điểm", ColumnKind.Decimal), new("Xếp loại", ColumnKind.Text), .. Board.Kpis.Select(k => new ReportColumn(k.Name, ColumnKind.Decimal))];
            var rows = Board.Rows.Select(r => (object?[])[r.Rank, r.Name, r.Branch, r.WorkingDays, r.Total, r.Grade, .. Board.Kpis.Select(k => (object?)r.Scores.GetValueOrDefault(k.Code))]).ToList();
            bytes = ExcelExportService.Build(new ReportTable(cols, rows), $"Xếp loại và KPI tháng {Month.Month}/{Month.Year}", StatusText);
        }
        return File(bytes, ExcelStyle.ContentType, IsYear ? $"XepLoai_{Month.Year}.xlsx" : $"XepLoai_{Month:yyyy-MM}.xlsx");
    }

    public string StatusText => Board.IsFinal ? $"Tháng {Month.Month}/{Month.Year}, đã chốt"
        : Board.AsOf is { } d ? $"Tháng {Month.Month}/{Month.Year}, tạm tính đến hết ngày {d:dd/MM}" : $"Tháng {Month.Month}/{Month.Year}, chưa có số";

    public string Link(string? tab = null, int? branch = -1, string? grade = "~", string? month = null)
    {
        var q = new List<string> { "thang=" + (month ?? Month.ToString("yyyy-MM")) };
        if ((tab ?? Tab) == "nam") q.Add("tab=nam");
        q.Add("ph=" + BranchFilter.Arg(branch == -1 ? BranchId : branch));
        if ((grade == "~" ? Grade : grade) is { Length: > 0 } g) q.Add("xl=" + g);
        return "/admin/doi-ngu/kpi?" + string.Join("&", q);
    }

    private async Task<UserScope?> LoadAsync()
    {
        var s = await scope.CurrentAsync();
        if (!access.CanViewScores(s)) return null;
        var today = clock.BusinessDate(clock.UtcNow);
        Month = DateOnly.TryParseExact(MonthQuery, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m) ? m : new DateOnly(today.Year, today.Month, 1);
        BranchId = BranchFilter.Resolve(Request, "ph", BranchId, s);
        if (BranchId is { } b && !scope.CanSeeBranch(s, b)) BranchId = null;
        if (Grade is not ("A" or "B" or "C" or "D")) Grade = null;
        Board = await kpi.MonthBoardAsync(s, Month.Year, Month.Month, BranchId, Grade);
        Branches = (await scope.Branches(s).AsNoTracking().Where(x => x.IsActive).OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }).ToListAsync()).Select(x => (x.Id, x.Name)).ToList();
        return s;
    }
}
