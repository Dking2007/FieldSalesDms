using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin.Products.Notices;

/// <summary>Soạn thông báo (A17): loại, tiêu đề, nội dung, ảnh, phân hiệu nhận (trống = toàn phòng), bắt buộc xác nhận, hiện đến ngày. Lưu nháp hoặc đăng ngay.</summary>
[HasPermission(Perm.AnnouncementsSend)]
public class EditModel(AnnouncementService notices, ScopeService scope, IClock clock) : PageModel
{
    public sealed class Form
    {
        public AnnouncementType Type { get; set; } = AnnouncementType.CompanyNews;
        public string? Title { get; set; }
        public string? Body { get; set; }
        public List<int> BranchIds { get; set; } = [];
        public bool RequireAck { get; set; }
        public DateOnly? ExpiresOn { get; set; }
        public int? ProductId { get; set; }
    }

    [BindProperty] public Form Input { get; set; } = new();
    public int? Id { get; private set; }
    public string? ImagePath { get; private set; }
    public bool IsAutoDraft { get; private set; }
    public List<Branch> Branches { get; private set; } = [];
    public bool CanWholeDepartment { get; private set; }

    public string? Error(string key) => ModelState.TryGetValue(key, out var e) ? e.Errors.FirstOrDefault()?.ErrorMessage : null;

    public async Task<IActionResult> OnGetAsync(int? id)
    {
        var s = await scope.CurrentAsync();
        if (id is { } i)
        {
            var a = await notices.GetForOfficeAsync(s, i);
            if (a is null) return NotFound();
            if (a.Status != AnnouncementStatus.Draft || !notices.CanManageNotice(s, a)) return RedirectToPage("Track", new { id = i });
            Input = new Form { Type = a.Type, Title = a.Title, Body = a.Body, BranchIds = a.Branches.Select(b => b.BranchId).ToList(), RequireAck = a.RequireAck,
                ExpiresOn = a.ExpiresAtUtc is { } e ? clock.BusinessDate(e).AddDays(-1) : null, ProductId = a.ProductId };
            (Id, ImagePath, IsAutoDraft) = (a.Id, a.ImagePath, a.IsAutoDraft);
        }
        Input.ExpiresOn ??= clock.BusinessDate(clock.UtcNow).AddDays(7);
        // Thông báo mới của Giám sát chọn sẵn phân hiệu được giao, bỏ chọn hết là gửi toàn phòng (BR-51)
        if (id is null && s.AssignedBranchIds is { Count: > 0 } own) Input.BranchIds = [.. own];
        await LoadAsync(s);
        return Page();
    }

    public Task<IActionResult> OnPostSaveAsync(int? id, IFormFile? image) => SubmitAsync(id, image, publish: false);

    public Task<IActionResult> OnPostPublishAsync(int? id, IFormFile? image) => SubmitAsync(id, image, publish: true);

    private async Task<IActionResult> SubmitAsync(int? id, IFormFile? image, bool publish)
    {
        var s = await scope.CurrentAsync();
        var saved = await notices.SaveDraftAsync(s, new AnnouncementInput(id, Input.Title, Input.Body, Input.Type, Input.ProductId, Input.BranchIds, Input.RequireAck, Input.ExpiresOn));
        if (this.Check(saved))
        {
            id = saved.Value;
            if (image is { Length: > 0 })
            {
                await using var stream = image.OpenReadStream();
                if (await notices.SetImageAsync(s, id.Value, stream) is { } imgError) ModelState.AddModelError("image", imgError);
            }
            if (ModelState.IsValid && !publish) return this.Saved("Đã lưu nháp.", "Edit", new { id });
            if (ModelState.IsValid && this.Check(await notices.PublishAsync(s, id.Value)))
                return this.Saved("Đã đăng thông báo.", "Track", new { id });
        }
        Id = id;
        if (id is { } i && await notices.GetForOfficeAsync(s, i) is { } a) (ImagePath, IsAutoDraft) = (a.ImagePath, a.IsAutoDraft);
        await LoadAsync(s);
        return Page();
    }

    private async Task LoadAsync(UserScope s)
    {
        Branches = await scope.Branches(s).Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();
        CanWholeDepartment = s.AllBranches;
    }
}
