using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Outlets;

public class EditModel(OutletService outlets, CustomFieldService fields, ScopeService scope, AppDbContext db, PermissionService perms) : CatalogPageModel(perms)
{
    public Outlet? Outlet { get; private set; }
    public List<IGrouping<string, (int Id, string Name)>> Communes { get; private set; } = [];
    public List<AppUser> Reps { get; private set; } = [];
    public CustomFieldForm Extra { get; private set; } = null!;
    public LatLngPicker Pin { get; private set; } = null!;
    [BindProperty] public OutletInput? Input { get; set; }

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        var s = await scope.CurrentAsync();
        if (id is null ? !CanEdit : (Outlet = await outlets.FindAsync(s, id.Value)) is null) return id is null ? Forbid() : NotFound();
        var o = Outlet;
        Input = o is null
            ? new(null, "", null, null, null, null, 0, OutletType.Grocery, null, null, null, null, null, null)
            : new(o.Id, o.Name, o.OwnerName, o.Phone, o.SecondaryPhone, o.Address, o.CommuneId, o.Type, GeoPoint.Text(o.Latitude), GeoPoint.Text(o.Longitude),
                o.RetailLicenseNo, o.RetailLicenseExpiry, o.AssignedRepId, CustomFieldService.Parse(o.CustomFields));
        await LoadAsync(s);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(int? id)
    {
        var s = await scope.CurrentAsync();
        if (ModelState.IsValid && this.Check(await outlets.SaveAsync(s, Input! with { Id = id }))) return this.Saved("Đã lưu điểm bán.", "/Admin/Outlets/Index");
        if (id is not null && (Outlet = await outlets.FindAsync(s, id.Value)) is null) return NotFound();
        await LoadAsync(s);
        return Page();
    }

    private async Task LoadAsync(UserScope s)
    {
        // Chỉ xã ở tỉnh có phân hiệu: cả nước hơn ba nghìn xã thì không chọn nổi
        var communes = await scope.Communes(s).Where(c => c.Id == Input!.CommuneId || scope.Branches(s).Any(b => b.ProvinceId == c.ProvinceId)).OrderBy(c => c.Name)
            .Select(c => new { c.Id, c.Name, Province = c.Province.Name, Area = db.SalesAreaCommunes.Where(x => x.CommuneId == c.Id && x.SalesArea.IsActive).Select(x => x.SalesArea.Name).FirstOrDefault() }).ToListAsync();
        Communes = communes.GroupBy(c => c.Area is null ? $"{c.Province}, chưa vào khu vực" : $"{c.Province}, {c.Area}", c => (c.Id, c.Name)).OrderBy(g => g.Key).ToList();
        Reps = await scope.Reps(s).AsNoTracking().OrderBy(u => u.FullName).ToListAsync();
        Extra = new(await fields.ActiveAsync(CustomFieldEntity.Outlet), Input!.CustomFields ?? []);
        // Chưa có vị trí thì mở bản đồ ở giữa các điểm đã có, chưa có điểm nào thì ở vị trí mặc định
        var near = (await scope.Outlets(s).Where(o => o.Latitude != null).GroupBy(_ => 1).Select(g => new { Lat = g.Average(o => o.Latitude), Lng = g.Average(o => o.Longitude) }).ToListAsync()).SingleOrDefault();
        Pin = new(Input.Latitude, Input.Longitude, near?.Lat ?? 21.85, near?.Lng ?? 106.76);
    }
}
