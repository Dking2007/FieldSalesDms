using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Catalog;

public class CommunesModel(AppDbContext db, GeoImportService geo, PermissionService perms) : CatalogPageModel(perms)
{
    public record Row(string Name, string Province, IReadOnlyList<string> OldNames);

    public List<Province> Provinces { get; private set; } = [];
    public PagedList<Row> Rows { get; private set; } = null!;
    public IReadOnlyList<string> Errors { get; private set; } = [];
    public string? Q { get; private set; }
    public int? Province { get; private set; }

    public async Task OnGetAsync(string? q, int? province, int p = 1)
    {
        (Q, Province) = (q, province);
        Provinces = await db.Provinces.AsNoTracking().OrderBy(x => x.Name).ToListAsync();
        var communes = db.Communes.AsNoTracking().Where(c => province == null || c.ProvinceId == province);
        foreach (var t in TextSearch.Tokens(q)) communes = communes.Where(c => c.SearchText.Contains(t));
        Rows = await communes.OrderBy(c => c.Province.Name).ThenBy(c => c.Name)
            .Select(c => new Row(c.Name, c.Province.Name, c.Aliases.Select(a => a.OldName).ToList())).ToPagedAsync(p);
    }

    public async Task<IActionResult> OnPostReloadAsync()
    {
        var r = await geo.ImportDefaultAsync();
        Errors = r.Errors;
        if (r.Errors.Count > 0) { await OnGetAsync(null, null); return Page(); }
        TempData["Ok"] = $"Đã nạp {r.Provinces} tỉnh, {r.Communes} xã phường, {r.Aliases} tên cũ.";
        return RedirectToPage();
    }
}
