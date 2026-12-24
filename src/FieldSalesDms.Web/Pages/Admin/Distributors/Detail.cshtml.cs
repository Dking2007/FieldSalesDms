using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Import;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Distributors;

/// <summary>Hồ sơ nhà phân phối: đăng ký, duyệt, kho, tồn đầu.</summary>
public class DetailModel(DistributorService distributors, DistributorLedgerService ledger, ProductService products, ScopeService scope, FieldSalesDms.Web.Data.AppDbContext db, PermissionService perms) : CatalogPageModel(perms)
{
    public Distributor? Distributor { get; private set; }
    public DistributorLedger? Ledger { get; private set; }
    public List<Branch> Branches { get; private set; } = [];
    public List<Product> Products { get; private set; } = [];
    public List<DistributorOpeningStock> Openings { get; private set; } = [];
    public LatLngPicker Pin { get; private set; } = null!;
    public string? ActionError { get; private set; }
    [BindProperty] public DistributorInput? Input { get; set; }

    public async Task<IActionResult> OnGetAsync(int? id) => id is null && !CanEdit ? Forbid() : await LoadAsync(id, fill: true) ? Page() : NotFound();

    public async Task<IActionResult> OnPostAsync(int? id, IFormFile? image)
    {
        var s = await scope.CurrentAsync();
        if (ModelState.IsValid)
        {
            var r = await distributors.SaveAsync(s, Input! with { Id = id });
            if (this.Check(r))
            {
                var error = image is null ? null : await distributors.SetLicensePhotoAsync(s, r.Value, image.OpenReadStream());
                if (error is null) return this.Saved("Đã lưu hồ sơ.", null, new { id = r.Value });
                id = r.Value; // hồ sơ đã lưu, chỉ ảnh hỏng
                ModelState.AddModelError("image", error);
            }
        }
        return await LoadAsync(id, fill: false) ? Page() : NotFound();
    }

    public async Task<IActionResult> OnPostStatusAsync(int id, DistributorStatus to, string? reason) =>
        await DoneAsync(id, await distributors.ChangeStatusAsync(await scope.CurrentAsync(), id, to, reason), $"Đã chuyển sang {Labels.Of(to)}.");

    public async Task<IActionResult> OnPostWarehouseAsync(int id, int? warehouseId, string? name, string? address, bool active) =>
        await DoneAsync(id, await distributors.SaveWarehouseAsync(await scope.CurrentAsync(), id, warehouseId, name, address, active), "Đã lưu kho.");

    public async Task<IActionResult> OnPostOpeningAsync(int id, DateOnly? asOf, Dictionary<int, string?> quantities)
    {
        var q = quantities.Select(x => (x.Key, Value: ExcelSheetReader.Whole(x.Value ?? ""))).Where(x => x.Value is not null).ToDictionary(x => x.Key, x => x.Value!.Value);
        var error = q.Values.Contains(-1) ? "Số bao là số nguyên, không âm." : await distributors.SetOpeningStockAsync(await scope.CurrentAsync(), id, asOf, q);
        return await DoneAsync(id, error, "Đã lưu tồn đầu.");
    }

    private async Task<IActionResult> DoneAsync(int id, string? error, string ok)
    {
        if (error is null) return this.Saved(ok, null, new { id });
        ActionError = error;
        ModelState.Clear();
        return await LoadAsync(id, fill: true) ? Page() : NotFound();
    }

    private async Task<bool> LoadAsync(int? id, bool fill)
    {
        var s = await scope.CurrentAsync();
        Branches = await scope.Branches(s).OrderBy(b => b.Name).ToListAsync();
        if (id is not null)
        {
            if (await distributors.FindAsync(s, id.Value) is not { } d) return false;
            Distributor = d;
            Ledger = await ledger.FindAsync(s, d.Id);
            Products = await products.ListAsync();
            Openings = await db.DistributorOpeningStocks.AsNoTracking().Include(x => x.Product).Where(x => x.DistributorId == d.Id).OrderByDescending(x => x.AsOf).ThenBy(x => x.Product.SortOrder).Take(50).ToListAsync();
        }
        if (fill) Input = Distributor is { } x
            ? new(x.Id, x.Name, x.BranchId, x.Address, x.ContactName, x.Phone, GeoPoint.Text(x.Lat), GeoPoint.Text(x.Lng), x.LicenseNo, x.LicenseExpiresOn, x.Note)
            : new(null, null, Branches.Count == 1 ? Branches[0].Id : 0, null, null, null, null, null, null, null, null);
        Pin = new(Input!.Latitude, Input.Longitude, 21.85, 106.76);
        return true;
    }
}
