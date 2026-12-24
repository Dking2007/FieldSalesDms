using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin;

/// <summary>A14 Nhật ký sửa đổi: lọc ngày, người, loại, chữ tìm; 25 dòng một trang, việc lặp liền nhau gộp một dòng; xuất Excel. Dòng hiện theo quyền người xem.</summary>
[HasPermission(Perm.AuditView)]
public class AuditModel(AuditQueryService audit, AppDbContext db, IClock clock) : PageModel
{
    [BindProperty(SupportsGet = true)] public DateOnly? From { get; set; }
    [BindProperty(SupportsGet = true)] public DateOnly? To { get; set; }
    [BindProperty(SupportsGet = true, Name = "nguoi")] public Guid? UserId { get; set; }
    [BindProperty(SupportsGet = true, Name = "loai")] public AuditGroup? Group { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNo { get; set; } = 1;

    public PagedList<AuditRow> Rows { get; private set; } = new([], 0, 1, 25);
    public IReadOnlyList<AuditGroup> Groups { get; private set; } = [];
    public List<(Guid Id, string Name)> People { get; private set; } = [];
    public DateOnly Today { get; private set; }

    private AuditFilter Filter()
    {
        Today = clock.BusinessDate(clock.UtcNow);
        var to = To ?? Today;
        var from = From ?? to.AddDays(-6); // mặc định 7 ngày qua
        if (from > to) (from, to) = (to, from);
        (From, To) = (from, to);
        return new AuditFilter(from, to, UserId, Group, Search, Math.Max(1, PageNo));
    }

    public async Task OnGetAsync(CancellationToken ct)
    {
        var f = Filter();
        Rows = await audit.QueryAsync(f, User, ct);
        Groups = await audit.VisibleGroupsAsync(User);
        People = (await db.Users.AsNoTracking().Where(u => db.AuditLogs.Any(a => a.UserId == u.Id)).OrderBy(u => u.FullName)
            .Select(u => new { u.Id, u.FullName }).ToListAsync(ct)).Select(u => (u.Id, u.FullName)).ToList();
    }

    public async Task<IActionResult> OnGetExportAsync(CancellationToken ct)
    {
        var f = Filter();
        return File(await audit.ExportAsync(f, User, ct), ExcelStyle.ContentType, $"NhatKy_{f.From:yyyyMMdd}_{f.To:yyyyMMdd}.xlsx");
    }

    public string DayTitle(DateOnly d) =>
        (d == Today ? "Hôm nay, " : d == Today.AddDays(-1) ? "Hôm qua, " : "") + d.ToString(d.Year == Today.Year ? "dd/MM" : "dd/MM/yyyy");
}
