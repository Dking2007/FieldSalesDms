using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Import;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Distributors;

/// <summary>Ghi số công ty xuất và nhà phân phối báo bán ra (BR-188, BR-189).</summary>
public class EntriesModel(DistributorEntryService entries, DistributorLedgerService ledger, ProductService products, ScopeService scope, IClock clock, PermissionService perms) : CatalogPageModel(perms)
{
    public record Row(int Id, bool IsReport, int DistributorId, string Distributor, string When, string No, string What, int Total, DateTime At);

    /// <summary>A là ngày xuất hoặc đầu kỳ, B là cuối kỳ, C là ngày nhận báo cáo.</summary>
    public record Form(int DistributorId, DateOnly? A, DateOnly? B, DateOnly? C, string? No, Dictionary<int, string?>? Quantities, string? Reason);

    [BindProperty(SupportsGet = true, Name = "ban-ra")] public bool IsReport { get; set; }
    [BindProperty(SupportsGet = true, Name = "npp")] public int? Selected { get; set; }
    [BindProperty(SupportsGet = true, Name = "sua")] public int? EditId { get; set; }
    [BindProperty] public Form? Input { get; set; }
    public List<Distributor> Distributors { get; private set; } = [];
    public List<Product> Products { get; private set; } = [];
    public List<Row> Recent { get; private set; } = [];
    public DistributorLedger? Ledger { get; private set; }
    public string Here(int? edit = null) => $"/admin/distributors/entries?npp={Selected}" + (IsReport ? "&ban-ra=true" : "") + (edit is null ? "" : $"&sua={edit}");

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (EditId is { } id)
        {
            Input = IsReport
                ? await entries.Reports(s).Where(x => x.Id == id).Select(x => new { x.DistributorId, x.FromDate, x.ToDate, x.ReceivedOn, Lines = x.Lines.Select(l => new { l.ProductId, l.Quantity }).ToList() }).SingleOrDefaultAsync() is { } r
                    ? new(r.DistributorId, r.FromDate, r.ToDate, r.ReceivedOn, null, r.Lines.ToDictionary(l => l.ProductId, l => (string?)l.Quantity.ToString("N0")), null) : null
                : await entries.Shipments(s).Where(x => x.Id == id).Select(x => new { x.DistributorId, x.ShippedOn, x.CompanyDocNo, Lines = x.Lines.Select(l => new { l.ProductId, l.Quantity }).ToList() }).SingleOrDefaultAsync() is { } p
                    ? new(p.DistributorId, p.ShippedOn, null, null, p.CompanyDocNo, p.Lines.ToDictionary(l => l.ProductId, l => (string?)l.Quantity.ToString("N0")), null) : null;
            if (Input is null) return NotFound();
            Selected = Input.DistributorId;
        }
        await LoadAsync(s);
        var today = clock.BusinessDate(clock.UtcNow);
        Input ??= new(Selected ?? 0, IsReport ? Ledger?.ReportedTo?.AddDays(1) : today, null, today, null, null, null);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var s = await scope.CurrentAsync();
        Selected = Input!.DistributorId;
        if (ModelState.IsValid)
        {
            var q = (Input.Quantities ?? []).Select(x => (x.Key, Value: ExcelSheetReader.Whole(x.Value ?? ""))).Where(x => x.Value is not null).ToDictionary(x => x.Key, x => x.Value!.Value);
            if (q.Values.Contains(-1)) ModelState.AddModelError("Input.Quantities", "Số bao là số nguyên, không âm.");
            else if (this.Check(IsReport
                ? await entries.SaveReportAsync(s, new(EditId, Input.DistributorId, Input.A, Input.B, Input.C, q, Input.Reason))
                : await entries.SaveShipmentAsync(s, new(EditId, Input.DistributorId, Input.A, Input.No, q, Input.Reason))))
            {
                TempData["Ok"] = IsReport ? "Đã lưu số bán ra." : "Đã lưu phiếu công ty xuất.";
                return Redirect(Here());
            }
        }
        await LoadAsync(s);
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync()
    {
        var s = await scope.CurrentAsync();
        var error = IsReport ? await entries.DeleteReportAsync(s, EditId ?? 0, Input?.Reason) : await entries.DeleteShipmentAsync(s, EditId ?? 0, Input?.Reason);
        if (error is null)
        {
            TempData["Ok"] = "Đã xóa. Nhật ký vẫn giữ số cũ.";
            return Redirect(Here());
        }
        Input = null;
        ModelState.Clear();
        ModelState.AddModelError("Input.Reason", error);
        return await OnGetAsync();
    }

    private async Task LoadAsync(UserScope s)
    {
        Distributors = await scope.Distributors(s).AsNoTracking().Include(d => d.Province).Where(d => d.Status == DistributorStatus.Active || d.Id == Selected).OrderBy(d => d.Name).ToListAsync();
        if (Distributors.All(d => d.Id != Selected)) Selected = Distributors.FirstOrDefault()?.Id;
        Products = await products.ListAsync(includeDiscontinued: EditId is not null);
        if (Selected is { } id) Ledger = await ledger.FindAsync(s, id);

        var ships = await entries.Shipments(s).OrderByDescending(x => x.Id).Take(20)
            .Select(x => new { x.Id, x.DistributorId, x.Distributor.Name, x.ShippedOn, x.CompanyDocNo, x.CreatedAtUtc, Lines = x.Lines.OrderBy(l => l.Product.SortOrder).Select(l => new { l.Product.ShortName, l.Quantity }).ToList() }).ToListAsync();
        var reports = await entries.Reports(s).OrderByDescending(x => x.Id).Take(20)
            .Select(x => new { x.Id, x.DistributorId, x.Distributor.Name, x.FromDate, x.ToDate, x.CreatedAtUtc, Lines = x.Lines.OrderBy(l => l.Product.SortOrder).Select(l => new { l.Product.ShortName, l.Quantity }).ToList() }).ToListAsync();
        Recent = ships.Select(x => new Row(x.Id, false, x.DistributorId, x.Name, x.ShippedOn.ToString("dd/MM/yyyy"), x.CompanyDocNo, string.Join(", ", x.Lines.Select(l => $"{l.ShortName} {l.Quantity:N0}")), x.Lines.Sum(l => l.Quantity), x.CreatedAtUtc))
            .Concat(reports.Select(x => new Row(x.Id, true, x.DistributorId, x.Name, $"{x.FromDate:dd/MM} – {x.ToDate:dd/MM/yyyy}", "", string.Join(", ", x.Lines.Select(l => $"{l.ShortName} {l.Quantity:N0}")), x.Lines.Sum(l => l.Quantity), x.CreatedAtUtc)))
            .OrderByDescending(x => x.At).Take(20).ToList();
    }
}
