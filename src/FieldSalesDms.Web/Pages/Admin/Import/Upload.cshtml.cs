using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Import;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Import;

/// <summary>Tải file mẫu, chọn file để xem trước.</summary>
public class UploadModel(ImportService imports, DataLoadService load, ScopeService scope, AppDbContext db, PermissionService perms) : CatalogPageModel(perms)
{
    private const long MaxBytes = 10 * 1024 * 1024;

    [BindProperty(SupportsGet = true)] public string Slug { get; set; } = "";
    public ImportSlot? Slot => ImportSlot.All.FirstOrDefault(x => x.Slug == Slug);
    public string? Error { get; private set; }
    /// <summary>Chỉ dùng cho điểm bán cũ: ai đang giữ sổ.</summary>
    public List<AppUser> Reps { get; private set; } = [];
    [BindProperty] public string? Rep { get; set; }
    [BindProperty] public string? Month { get; set; }

    public async Task<IActionResult> OnGetAsync() => Slot is null ? NotFound() : CanEdit ? await ShowAsync() : Forbid();

    public async Task<IActionResult> OnGetTemplateAsync() => Slot is null ? NotFound()
        : File(ImportFiles.Template(imports.For(Slot.Kind), await db.Products.AsNoTracking().Where(p => p.Status != ProductStatus.Discontinued).OrderBy(p => p.SortOrder).ToListAsync()),
            ExcelStyle.ContentType, $"Mau_{Slot.Slug}.xlsx");

    public async Task<IActionResult> OnPostAsync(IFormFile? file)
    {
        if (Slot is null) return NotFound();
        if (await load.LockedReasonAsync(await scope.CurrentAsync(), Slot) is { } locked) Error = locked;
        else if (file is null || file.Length == 0) Error = "Chọn file Excel.";
        else if (file.Length > MaxBytes) Error = "File quá 10 MB. Hãy chia nhỏ rồi nạp từng phần.";
        else
        {
            var options = new Dictionary<string, string>();
            if (!string.IsNullOrEmpty(Rep)) options["rep"] = Rep;
            if (!string.IsNullOrEmpty(Month)) options["month"] = Month;
            var r = await imports.PreviewAsync(await scope.CurrentAsync(), Slot.Kind, file.OpenReadStream(), file.FileName, options);
            if (r.Ok) return RedirectToPage("/Admin/Import/Batch", new { id = r.Value });
            Error = r.Error;
        }
        return await ShowAsync();
    }

    private async Task<IActionResult> ShowAsync()
    {
        Error ??= await load.LockedReasonAsync(await scope.CurrentAsync(), Slot!);
        if (Slot!.Kind == ImportKind.LegacyOutlets) Reps = await scope.Reps(await scope.CurrentAsync()).AsNoTracking().OrderBy(u => u.FullName).ToListAsync();
        return Page();
    }
}
