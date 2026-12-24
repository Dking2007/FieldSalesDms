using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Import;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Import;

/// <summary>Xem trước một file đã đọc: lọc, sửa từng dòng, xác nhận cột, rồi nhập.</summary>
public class BatchModel(ImportService imports, ScopeService scope, AppDbContext db, PermissionService perms) : CatalogPageModel(perms)
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    [BindProperty(SupportsGet = true, Name = "loc")] public ImportRowStatus? Filter { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNo { get; set; } = 1;
    /// <summary>Dòng đang mở để sửa.</summary>
    public int? Editing { get; private set; }
    public ImportBatch Batch { get; private set; } = null!;
    public ImportSlot Slot { get; private set; } = null!;
    public IRowImporter Importer { get; private set; } = null!;
    public PagedList<ImportRow> Rows { get; private set; } = null!;
    public List<Product> Products { get; private set; } = [];
    public string? Error { get; private set; }
    public string Here(object? more = null) => Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString($"/admin/import/lo/{Id}",
        new Dictionary<string, string?> { ["loc"] = Filter?.ToString(), ["p"] = PageNo == 1 ? null : PageNo.ToString(), ["sua"] = more?.ToString() }.Where(x => x.Value is not null));

    public Task<IActionResult> OnGetAsync(int? sua) => ShowAsync(sua);

    public async Task<IActionResult> OnGetErrorsAsync() => await imports.FindAsync(await scope.CurrentAsync(), Id) is not { } batch ? NotFound()
        : File(ImportFiles.Errors(imports.For(batch.Kind), batch), ExcelStyle.ContentType, "ChuaNhapDuoc_" + Path.GetFileNameWithoutExtension(batch.FileName) + ".xlsx");

    /// <summary>keys[i] là tên ô, cells[i] là giá trị.</summary>
    public async Task<IActionResult> OnPostRowAsync(int no, string[] keys, string?[] cells, ImportRowAction action)
    {
        var s = await scope.CurrentAsync();
        Error = await imports.EditRowAsync(s, Id, no, keys.Zip(cells).DistinctBy(x => x.First).ToDictionary(x => x.First, x => x.Second)) ?? await imports.SetActionAsync(s, Id, no, action);
        return Error is null ? Redirect(Here()) : await ShowAsync(no);
    }

    public async Task<IActionResult> OnPostColumnsAsync(string[] keys, int[] products)
    {
        Error = await imports.ConfirmColumnsAsync(await scope.CurrentAsync(), Id, keys.Zip(products).DistinctBy(x => x.First).ToDictionary(x => x.First, x => x.Second == 0 ? (int?)null : x.Second));
        return Error is null ? Redirect(Here()) : await ShowAsync(null);
    }

    public async Task<IActionResult> OnPostCommitAsync()
    {
        var r = await imports.CommitAsync(await scope.CurrentAsync(), Id);
        if (r.Ok) return this.Saved($"Đã nhập {r.Value:N0} dòng.", null, new { Id });
        Error = r.Error;
        return await ShowAsync(null);
    }

    private async Task<IActionResult> ShowAsync(int? editing)
    {
        if (await imports.FindAsync(await scope.CurrentAsync(), Id) is not { } batch) return NotFound();
        (Batch, Slot, Importer) = (batch, ImportSlot.Of(batch.Kind), imports.For(batch.Kind));
        Editing = batch.CommittedAtUtc is null ? editing : null;
        var rows = batch.Rows.Where(r => Filter is null || r.Status == Filter).ToList();
        var page = Math.Clamp(PageNo, 1, Math.Max(1, (rows.Count + 24) / 25));
        Rows = new(rows.Skip((page - 1) * 25).Take(25).ToList(), rows.Count, page, 25);
        if (batch.Columns.Count > 0) Products = await db.Products.AsNoTracking().OrderBy(p => p.SortOrder).ToListAsync();
        return Page();
    }
}
