using System.Globalization;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Archive;
using FieldSalesDms.Web.Services.Authorization;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.LuuTru;

/// <summary>
/// Kho gói lưu trữ có khóa (A29, BR-164..167). Trưởng phòng tạo kho và giữ khóa khôi phục; Bộ phận tổng hợp niêm phong, đặt và đổi mật khẩu;
/// Trưởng phòng và Tổng hợp mở bằng mật khẩu; Giám sát, chuyên viên không vào được. Gói đang mở xem được trong phần mềm hoặc tải ra dạng ZIP mã hóa AES-256 (BR-167).
/// Trang không được lưu đệm (khóa khôi phục, nội dung gói).
/// </summary>
[HasPermission(Perm.ArchiveOpen)]
public class KhoModel(ArchiveService archive, ArchiveVaultService vaults, ScopeService scope) : PageModel
{
    public const int PreviewRows = 200;

    [BindProperty(SupportsGet = true, Name = "ky")] public string? KeyText { get; set; }
    [BindProperty(SupportsGet = true, Name = "phanHieu")] public int? BranchId { get; set; }
    [BindProperty(SupportsGet = true, Name = "goi")] public int? OpenId { get; set; }
    [BindProperty(SupportsGet = true, Name = "tep")] public string? FileName { get; set; }

    public UserScope Scope { get; private set; } = null!;
    public bool HasVault { get; private set; }
    public IReadOnlyList<ArchivePackageRow> Packages { get; private set; } = [];
    public IReadOnlyList<PeriodKey> Sealable { get; private set; } = [];
    public IReadOnlyList<Branch> Branches { get; private set; } = [];
    public ArchiveSession? Session { get; private set; }
    public bool SessionExpired { get; private set; }
    public IReadOnlyList<string[]>? Sheet { get; private set; }
    public bool SheetTruncated { get; private set; }
    public string? ImageUrl { get; private set; }
    public string? RecoveryKeyShown { get; private set; }
    public string? Error { get; private set; }
    [TempData] public string? Notice { get; set; }

    public bool CanSeal => ArchiveService.CanSeal(Scope);
    public bool CanRecover => ArchiveService.CanRecover(Scope);
    public bool CanCreateVault => ArchiveVaultService.CanCreate(Scope);

    private async Task<bool> LoadAsync()
    {
        Response.Headers.CacheControl = "no-store";
        Scope = await scope.CurrentAsync();
        if (!ArchiveService.CanSee(Scope)) return false;
        HasVault = await vaults.ExistsAsync();
        Packages = await archive.ListAsync(Scope);
        if (CanSeal)
        {
            Sealable = await archive.SealablePeriodsAsync();
            Branches = await scope.Branches(Scope).AsNoTracking().OrderBy(b => b.Name).ToListAsync();
        }
        return true;
    }

    public async Task<IActionResult> OnGetAsync()
    {
        if (!await LoadAsync()) return Forbid();
        return await ShowAsync();
    }

    private async Task<IActionResult> ShowAsync()
    {
        if (OpenId is not { } id) return Page();
        Session = await archive.GetSessionAsync(Scope, id);
        SessionExpired = Session is null;
        if (Session?.Files.FirstOrDefault(f => f.Name == FileName) is { } file)
        {
            if (file.IsImage) ImageUrl = $"?handler=File&goi={id}&tep={Uri.EscapeDataString(file.Name)}";
            else if (file.IsSheet && await archive.ReadFileAsync(Scope, id, file.Name) is { } bytes) (Sheet, SheetTruncated) = ReadSheet(bytes);
        }
        return Page();
    }

    /// <summary>Ảnh bản có dấu trong gói đang mở, chỉ xem trong trang (không tải tệp ra ngoài).</summary>
    public async Task<IActionResult> OnGetFileAsync()
    {
        Response.Headers.CacheControl = "no-store";
        var s = await scope.CurrentAsync();
        if (!ArchiveService.CanOpen(s) || OpenId is not { } id || string.IsNullOrEmpty(FileName)) return NotFound();
        var type = Path.GetExtension(FileName).ToLowerInvariant() switch { ".jpg" or ".jpeg" => "image/jpeg", ".png" => "image/png", ".webp" => "image/webp", _ => null };
        if (type is null || await archive.ReadFileAsync(s, id, FileName) is not { } bytes) return NotFound();
        return File(bytes, type);
    }

    public async Task<IActionResult> OnPostCreateVaultAsync(bool hieu)
    {
        if (!await LoadAsync()) return Forbid();
        if (!hieu) { Error = "Hãy đánh dấu đã hiểu cảnh báo trước khi tạo kho."; return Page(); }
        var (key, error) = await vaults.CreateAsync(Scope);
        if (error is not null) { Error = error; return Page(); }
        RecoveryKeyShown = RecoveryKey.Format(key!);
        HasVault = true;
        return Page();
    }

    public async Task<IActionResult> OnPostSealAsync(string? kySeal, int? phanHieuSeal, string? matKhau, string? nhapLai)
    {
        if (!await LoadAsync()) return Forbid();
        if (PeriodKey.Parse(kySeal) is not { } key) { Error = "Hãy chọn kỳ cần niêm phong."; return Page(); }
        if (matKhau != nhapLai) { Error = "Hai lần nhập mật khẩu không khớp."; return Page(); }
        var (p, error) = await archive.SealAsync(Scope, key, phanHieuSeal, matKhau ?? "");
        if (error is not null) { Error = error; return Page(); }
        Notice = $"Đã niêm phong {key.Label}. Hãy cất mật khẩu ở nơi an toàn: máy chủ không lưu mật khẩu.";
        return RedirectToPage(new { ky = key.ToString() });
    }

    public async Task<IActionResult> OnPostOpenAsync(int id, string? matKhau)
    {
        if (!await LoadAsync()) return Forbid();
        var (_, error) = await archive.OpenAsync(Scope, id, matKhau ?? "");
        if (error is not null) { Error = error; return Page(); }
        return RedirectToPage(new { goi = id });
    }

    /// <summary>
    /// Tải gói đang mở dạng ZIP mã hóa AES-256 (BR-167). ZIP ghi vào tệp tạm (chỉ có bản đã mã hóa), tệp tự xóa khi gửi xong hoặc khi lỗi.
    /// Tên handler có "Export" nên chịu giới hạn xuất tệp theo người (20 lần/phút).
    /// </summary>
    public async Task<IActionResult> OnPostExportZipAsync(int id, string? matKhauZip, string? nhapLai)
    {
        if (!await LoadAsync()) return Forbid();
        OpenId = id;
        if (matKhauZip != nhapLai) { Error = "Hai lần nhập mật khẩu không khớp."; return await ShowAsync(); }
        var temp = Path.Combine(Path.GetTempPath(), $"bsexport-{Guid.NewGuid():N}.zip");
        var file = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        try
        {
            var (name, error) = await archive.ExportAsync(Scope, id, matKhauZip ?? "", file, HttpContext.RequestAborted);
            if (error is not null)
            {
                await file.DisposeAsync();
                Error = error;
                return await ShowAsync();
            }
            file.Position = 0;
            return File(file, "application/zip", name);
        }
        catch
        {
            await file.DisposeAsync();
            throw;
        }
    }

    public async Task<IActionResult> OnPostCloseAsync()
    {
        if (!await LoadAsync()) return Forbid();
        archive.Close(Scope);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostPasswordAsync(int id, string? matKhauCu, string? matKhauMoi, string? nhapLai)
    {
        if (!await LoadAsync()) return Forbid();
        if (matKhauMoi != nhapLai) { Error = "Hai lần nhập mật khẩu mới không khớp."; return Page(); }
        if (await archive.ChangePasswordAsync(Scope, id, matKhauCu ?? "", matKhauMoi ?? "") is { } error) { Error = error; return Page(); }
        Notice = "Đã đổi mật khẩu gói. Mật khẩu cũ không còn dùng được.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRecoverAsync(int id, string? khoa, string? matKhauMoi, string? nhapLai)
    {
        if (!await LoadAsync()) return Forbid();
        if (matKhauMoi != nhapLai) { Error = "Hai lần nhập mật khẩu mới không khớp."; return Page(); }
        if (await archive.RecoverAsync(Scope, id, khoa ?? "", matKhauMoi ?? "") is { } error) { Error = error; return Page(); }
        Notice = "Đã đặt mật khẩu mới bằng khóa khôi phục. Hãy báo mật khẩu mới cho Bộ phận tổng hợp.";
        return RedirectToPage();
    }

    private static (IReadOnlyList<string[]> Rows, bool Truncated) ReadSheet(byte[] bytes)
    {
        try
        {
            using var book = new XLWorkbook(new MemoryStream(bytes));
            var ws = book.Worksheets.First();
            if (ws.RangeUsed() is not { } used) return ([], false);
            var cols = used.ColumnCount();
            var rows = used.Rows().Take(PreviewRows).Select(r => Enumerable.Range(1, cols).Select(c => r.Cell(c).GetFormattedString()).ToArray()).ToList();
            return (rows, used.RowCount() > PreviewRows);
        }
        catch (Exception e) when (e is InvalidDataException or ArgumentException or InvalidOperationException) { return ([], false); }
    }

    /// <summary>Dung lượng kiểu Việt Nam: 310 MB, 1,8 GB.</summary>
    public static string Size(long bytes)
    {
        var vi = CultureInfo.GetCultureInfo("vi-VN");
        return bytes switch
        {
            >= 1L << 30 => (bytes / (double)(1L << 30)).ToString("0.#", vi) + " GB",
            >= 1L << 20 => (bytes / (double)(1L << 20)).ToString("0.#", vi) + " MB",
            >= 1L << 10 => (bytes / (double)(1L << 10)).ToString("0", vi) + " KB",
            _ => bytes + " byte",
        };
    }
}
