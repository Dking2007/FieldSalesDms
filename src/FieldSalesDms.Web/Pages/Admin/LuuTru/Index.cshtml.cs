using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Archive;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.LuuTru;

/// <summary>
/// A29 Lưu trữ: cây năm → quý → tháng bên trái, dải số kỳ, bảng chuyên viên (10 người/trang, tìm nhanh), bấm một người thì hồ sơ đóng góp hiện bên phải.
/// Tháng đã chốt sổ: số cố định theo ảnh chụp lúc chốt. Tải gói zip: Tổng hợp, Trưởng phòng.
/// </summary>
[HasPermission(Perm.ArchiveOpen)]
public class IndexModel(PeriodArchiveService archive, PeriodBundleBuilder bundles, ArchiveService vault, ScopeService scope, IClock clock) : PageModel
{
    public const int PageSize = 10;
    [BindProperty(SupportsGet = true, Name = "ky")] public string? KeyText { get; set; }
    [BindProperty(SupportsGet = true, Name = "phanHieu")] public int? BranchId { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Search { get; set; }
    [BindProperty(SupportsGet = true, Name = "p")] public int PageNo { get; set; } = 1;
    [BindProperty(SupportsGet = true, Name = "nguoi")] public Guid? RepId { get; set; }

    public PeriodKey Key { get; private set; } = null!;
    public IReadOnlyList<ArchiveNode> Tree { get; private set; } = [];
    public PeriodView View { get; private set; } = null!;
    public RepContribution? Contribution { get; private set; }
    public IReadOnlyList<Branch> Branches { get; private set; } = [];
    public bool CanZip { get; private set; }
    public bool IsAdmin { get; private set; }
    /// <summary>Trưởng phòng, Tổng hợp thấy vùng kho gói có khóa (BR-165).</summary>
    public bool CanSeeVault { get; private set; }
    /// <summary>Tổng hợp, kỳ đã chốt sổ đủ tháng và phạm vi đang xem chưa có gói đang hiệu lực.</summary>
    public bool CanSealThis { get; private set; }
    /// <summary>Gói của kỳ đang xem (mọi phạm vi), mới nhất trước.</summary>
    public IReadOnlyList<ArchivePackageRow> PeriodPackages { get; private set; } = [];
    public int PackageCount { get; private set; }

    private PeriodKey KeyOrDefault()
    {
        if (PeriodKey.Parse(KeyText) is { } k) return k;
        var t = clock.BusinessDate(clock.UtcNow);
        return PeriodKey.OfMonth(t.Year, t.Month);
    }

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (s.IsRep) return Forbid();
        Key = KeyOrDefault();
        BranchId = BranchFilter.Resolve(Request, "phanHieu", BranchId, s);
        Tree = await archive.GetTreeAsync(s, BranchId);
        View = await archive.GetPeriodAsync(s, Key, BranchId, Search, PageNo, PageSize);
        if (RepId is { } rep) Contribution = await archive.GetContributionAsync(s, Key, rep);
        Branches = await scope.Branches(s).AsNoTracking().OrderBy(b => b.Name).ToListAsync();
        // Kỳ đã niêm phong (gói đang hiệu lực) thì chỉ còn "Mở" trong kho, không tải zip thường (BR-167, câu hỏi mở 10)
        var sealedNow = await vault.HasActivePackageAsync(Key, BranchId);
        CanZip = PeriodBundleBuilder.CanDownload(s) && !sealedNow;
        IsAdmin = s.Role == AppRoles.Admin;
        if (CanSeeVault = ArchiveService.CanSee(s))
        {
            var all = await vault.ListAsync(s);
            PackageCount = all.Count;
            PeriodPackages = all.Where(p => p.Key == Key).ToList();
            CanSealThis = ArchiveService.CanSeal(s) && !sealedNow && (await vault.SealablePeriodsAsync()).Contains(Key);
        }
        return Page();
    }

    public async Task<IActionResult> OnGetZipAsync()
    {
        var s = await scope.CurrentAsync();
        if (!PeriodBundleBuilder.CanDownload(s)) return Forbid();
        var key = KeyOrDefault();
        if (await vault.HasActivePackageAsync(key, BranchId)) return NotFound();
        var branch = BranchId is { } b ? await scope.Branches(s).Where(x => x.Id == b).Select(x => x.Name).FirstOrDefaultAsync() : null;
        var ms = new MemoryStream();
        await bundles.BuildAsync(s, key, BranchId, ms);
        ms.Position = 0;
        return File(ms, "application/zip", PeriodBundleBuilder.FileName(key, branch));
    }
}
