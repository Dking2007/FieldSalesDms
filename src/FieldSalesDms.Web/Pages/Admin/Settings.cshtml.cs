using FieldSalesDms.Web.Data.Seed;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin;

/// <summary>Một dòng của A13: giá trị đang lưu, nhóm, kiểu, đơn vị lấy ở DefaultSettings.</summary>
public record SettingRow(Setting S, DefaultSettings.Item Meta, bool Edit, string? Error, bool CanEdit)
{
    public string Id => "set-" + S.Key;
    public bool IsDefault => S.Value == Meta.Value;
    public string Shown => Meta.Kind == SettingKind.Bool ? (S.Value == "true" ? "Có" : "Không")
        : string.IsNullOrEmpty(S.Value) ? "Chưa đặt"
        : Meta.Kind == SettingKind.IntList ? string.Join(" · ", S.Value.Split(',').Select(x => long.TryParse(x, out var n) ? n.ToString("N0", Vi) : x)) : S.Value;
    private static readonly System.Globalization.CultureInfo Vi = System.Globalization.CultureInfo.GetCultureInfo("vi-VN");
}

/// <summary>Cấu hình (A13): ai có quyền "Sửa cấu hình"; nhóm KPI cần thêm quyền "Sửa trọng số KPI" (BR-213).</summary>
[HasPermission(Perm.SettingsEdit)]
public class SettingsModel(SettingService settings, PermissionService perms) : PageModel
{
    public List<(string Group, List<SettingRow> Rows)> Groups { get; private set; } = [];
    private bool _kpi;
    public bool CanEdit(Setting s) => _kpi || !s.AdminOnly;

    public override async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        _kpi = await perms.HasAsync(User, Perm.KpiManage);
        await next();
    }

    public async Task OnGetAsync()
    {
        var saved = (await settings.ListAsync()).ToDictionary(s => s.Key);
        Groups = DefaultSettings.Groups
            .Select(g => (g, DefaultSettings.All.Where(m => m.Group == g && saved.ContainsKey(m.Key))
                .Select(m => new SettingRow(saved[m.Key], m, false, null, CanEdit(saved[m.Key]))).ToList()))
            .Where(x => x.Item2.Count > 0).ToList();
    }

    public Task<IActionResult> OnGetRowAsync(string key) => Row(key, edit: false, error: null);
    public Task<IActionResult> OnGetEditAsync(string key) => Row(key, edit: true, error: null);

    public async Task<IActionResult> OnPostSaveAsync(string key, string value, string? reason)
    {
        var err = await settings.UpdateAsync(key, value ?? "", reason, _kpi);
        if (err is null) ViewData["Saved"] = true;
        return await Row(key, edit: err is not null, error: err, attempted: err is null ? null : value);
    }

    /// <summary>Công tắc Có/Không: lưu ngay, có nhật ký.</summary>
    public async Task<IActionResult> OnPostToggleAsync(string key)
    {
        var current = await settings.GetAsync(key);
        if (DefaultSettings.Find(key) is not { Kind: SettingKind.Bool } || current is null) return NotFound();
        var err = await settings.UpdateAsync(key, current == "true" ? "false" : "true", null, _kpi);
        if (err is null) ViewData["Saved"] = true;
        return await Row(key, edit: false, error: err);
    }

    public async Task<IActionResult> OnPostResetAsync(string key, string? reason)
    {
        var err = await settings.ResetAsync(key, reason, _kpi);
        if (err is null) ViewData["Saved"] = true;
        return await Row(key, edit: false, error: err);
    }

    private async Task<IActionResult> Row(string key, bool edit, string? error, string? attempted = null)
    {
        var s = (await settings.ListAsync()).FirstOrDefault(x => x.Key == key);
        if (s is null || DefaultSettings.Find(key) is not { } meta) return NotFound();
        if (attempted is not null) s.Value = attempted; // giữ chữ vừa gõ sai để sửa tiếp
        // Partial() tạo ViewData mới; chép cờ "Saved" để dòng vừa lưu thoáng xanh
        var result = Partial("_SettingRow", new SettingRow(s, meta, edit, error, CanEdit(s)));
        if (ViewData["Saved"] is true)
        {
            result.ViewData["Saved"] = true;
            this.Toast("Đã lưu, đã ghi nhật ký");
        }
        return result;
    }
}
