using System.Globalization;
using FieldSalesDms.Web.Data.Seed;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Pages.Admin;

/// <summary>A25 Trọng số KPI (BR-111..114): quyền kpi.manage. Mốc so sánh chỉ xem; không có ô nhập mốc doanh thu, sản lượng.</summary>
[HasPermission(Perm.KpiManage)]
public class KpiSettingsModel(KpiSettingsService svc, KpiAccess access, ScopeService scope, SettingService settings, PermissionService perms, IClock clock) : PageModel
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public sealed class RowInput
    {
        public int Id { get; set; }
        public int Weight { get; set; }
        public bool IsActive { get; set; }
        public string? Target { get; set; }
    }

    [BindProperty(SupportsGet = true, Name = "thang")] public string? MonthQuery { get; set; }
    [BindProperty] public List<RowInput> Rows { get; set; } = [];
    [BindProperty] public string? Reason { get; set; }
    [BindProperty] public Guid TargetRepId { get; set; }
    [BindProperty] public int TargetKpiId { get; set; }
    [BindProperty] public string? TargetValue { get; set; }

    public List<KpiDefinition> Kpis { get; private set; } = [];
    public IReadOnlyList<BaselineRow> Baselines { get; private set; } = [];
    public IReadOnlyList<RepTargetRow> RepTargets { get; private set; } = [];
    public List<(Guid Id, string Name)> Reps { get; private set; } = [];
    public int[] Thresholds { get; private set; } = [90, 75, 60];
    public string? WeightError { get; private set; }
    public string? TargetError { get; private set; }
    public DateOnly Month { get; private set; }

    public static string GroupName(KpiGroup g) => g switch { KpiGroup.Result => "Kết quả", KpiGroup.Activity => "Hoạt động", _ => "Kỷ luật" };

    /// <summary>Mục tiêu tự tính thì không có ô nhập, chỉ ghi cách tính.</summary>
    public static string? AutoTargetText(string code) => code switch
    {
        "K01" or "K02" => "Mốc tự tính",
        "K03" => "Trung bình toàn phòng",
        _ => null,
    };

    public static string Number(decimal? v) => v is { } x ? x.ToString("#,##0.##", Vi) : "";

    public async Task<IActionResult> OnGetAsync() => await LoadAsync() ? Page() : Forbid();

    public async Task<IActionResult> OnPostWeightsAsync()
    {
        var s = await scope.CurrentAsync();
        if (!access.CanEditKpiSettings(s)) return Forbid();
        var defs = (await svc.ListAsync()).ToDictionary(k => k.Id);
        var input = new List<KpiWeightInput>();
        foreach (var r in Rows.Where(r => defs.ContainsKey(r.Id)))
        {
            decimal? target = null;
            if (!string.IsNullOrWhiteSpace(r.Target))
            {
                if (!decimal.TryParse(r.Target.Trim(), NumberStyles.Number, Vi, out var t) && !decimal.TryParse(r.Target.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out t))
                {
                    WeightError = $"Mục tiêu của \"{defs[r.Id].Name}\" phải là số.";
                    break;
                }
                target = t;
            }
            input.Add(new(defs[r.Id].Code, r.Weight, r.IsActive, DefaultKpis.IsAutoTarget(defs[r.Id].Code) ? null : target));
        }
        WeightError ??= await svc.SaveWeightsAsync(s, input, Reason);
        if (WeightError is null)
        {
            TempData["Ok"] = "Đã lưu trọng số. Điểm tạm tính các tháng chưa chốt đã tính lại.";
            return RedirectToPage(new { thang = MonthQuery });
        }
        await LoadAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostTargetAsync()
    {
        var s = await scope.CurrentAsync();
        if (!access.CanEditKpiSettings(s)) return Forbid();
        await LoadAsync();
        var code = Kpis.FirstOrDefault(k => k.Id == TargetKpiId)?.Code ?? "";
        decimal? value = null;
        if (!string.IsNullOrWhiteSpace(TargetValue))
        {
            if (decimal.TryParse(TargetValue.Trim(), NumberStyles.Number, Vi, out var v)) value = v;
            else { TargetError = "Mục tiêu phải là số."; return Page(); }
        }
        TargetError = await svc.SetRepTargetAsync(s, TargetRepId, Month.Year, Month.Month, code, value, Reason);
        if (TargetError is not null) return Page();
        TempData["Ok"] = value is null ? "Đã bỏ mục tiêu riêng, dùng lại mục tiêu chung." : "Đã lưu mục tiêu riêng.";
        return RedirectToPage(new { thang = MonthQuery });
    }

    private async Task<bool> LoadAsync()
    {
        var s = await scope.CurrentAsync();
        if (!access.CanEditKpiSettings(s)) return false;
        var today = clock.BusinessDate(clock.UtcNow);
        Month = DateOnly.TryParseExact((MonthQuery ?? "") + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m) ? m : new DateOnly(today.Year, today.Month, 1);
        Kpis = await svc.ListAsync();
        if (Rows.Count == 0) Rows = Kpis.Select(k => new RowInput { Id = k.Id, Weight = k.Weight, IsActive = k.IsActive, Target = Number(k.DefaultTarget) }).ToList();
        Baselines = await svc.PreviewBaselinesAsync(s, Month.Year, Month.Month);
        RepTargets = await svc.RepTargetsAsync(s, Month.Year, Month.Month);
        Reps = (await scope.Reps(s).AsNoTracking().OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName }).ToListAsync()).Select(u => (u.Id, u.FullName)).ToList();
        Thresholds = await settings.GetIntListAsync("KpiGradeThresholds", [90, 75, 60]);
        ViewData[PageChrome.SubNav] = SettingsTabs.For(await perms.EffectiveAsync(User));
        return true;
    }
}
