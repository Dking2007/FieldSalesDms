using System.Globalization;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.Plan;

/// <summary>Sửa một ngày của kế hoạch tuần: Đi bán (chọn xã, chạm điểm bán gợi ý), Nhận hàng hoặc Nghỉ (BR-11, BR-12). Chỉ ngày sau hôm nay (BR-14).</summary>
public class DayModel(PlanService plans, ScopeService scope, IClock clock) : PageModel
{
    /// <summary>Gợi ý điểm bán của một xã đã chọn trong ngày.</summary>
    public sealed record OutletBlock(DateOnly Date, CommuneOption Commune, IReadOnlyList<OutletSuggestion> Items, IReadOnlySet<int> Planned, bool Editable, string? Error = null);

    /// <summary>Danh sách xã có ô chọn: xã đang chọn lên đầu, rồi kết quả tìm.</summary>
    public sealed record CommuneList(DateOnly Date, IReadOnlyList<CommuneOption> Checked, IReadOnlyList<CommuneOption> Options, string? Query);

    public DateOnly Date { get; private set; }
    public DateOnly Today { get; private set; }
    public bool Editable { get; private set; }
    public PlanDayType Type { get; private set; } = PlanDayType.Field;
    public bool Submitted { get; private set; }
    public CommuneList Communes { get; private set; } = null!;
    public List<OutletBlock> Blocks { get; } = [];
    public string? Error { get; private set; }
    public string? Done { get; private set; }

    public string Week => WeekMath.WeekStartOf(Date).ToString("yyyy-MM-dd");

    public async Task<IActionResult> OnGetAsync([FromQuery(Name = "d")] string? d, [FromQuery(Name = "da")] string? done)
    {
        if (!Pick(d)) return Redirect("/field/ke-hoach");
        await LoadAsync();
        Done = done == "luu" ? "Đã lưu. Chạm điểm bán bên dưới để thêm vào ngày này." : null;
        return Page();
    }

    /// <summary>Tìm xã không cần gõ dấu; giữ lại các xã đang chọn trên form.</summary>
    public async Task<IActionResult> OnGetCommunesAsync([FromQuery(Name = "d")] string? d, string? q, int[] communeIds)
    {
        if (!Pick(d)) return NotFound();
        var s = await scope.CurrentAsync();
        var check = await plans.CommunesByIdAsync(s, communeIds);
        var options = (await plans.CommuneOptionsAsync(s, q)).Where(o => check.All(c => c.Id != o.Id)).ToList();
        return Partial("_CommuneList", new CommuneList(Date, check, options, q));
    }

    public async Task<IActionResult> OnGetSuggestionsAsync([FromQuery(Name = "d")] string? d, int xa)
    {
        if (!Pick(d)) return NotFound();
        var s = await scope.CurrentAsync();
        return await BlockAsync(s, xa) is { } b ? Partial("_OutletSuggestions", b) : NotFound();
    }

    public async Task<IActionResult> OnPostSaveAsync([FromQuery(Name = "d")] string? d, PlanDayType type, int[] communeIds)
    {
        if (!Pick(d)) return Redirect("/field/ke-hoach");
        var s = await scope.CurrentAsync();
        Error = await plans.SetDayAsync(s, Date, type, communeIds);
        if (Error is null)
            return SeeOther(type == PlanDayType.Field && communeIds.Length > 0 ? $"/field/ke-hoach/ngay?d={Date:yyyy-MM-dd}&da=luu" : $"/field/ke-hoach?tuan={Week}&da=luu");
        await LoadAsync();
        Type = type;
        Communes = Communes with { Checked = await plans.CommunesByIdAsync(s, communeIds) };
        Communes = Communes with { Options = Communes.Options.Where(o => Communes.Checked.All(c => c.Id != o.Id)).ToList() };
        return Page();
    }

    /// <summary>Thêm hoặc bỏ một điểm bán dự kiến; htmx thay khung gợi ý của xã đó, không có htmx thì mở lại trang ngày.</summary>
    public async Task<IActionResult> OnPostToggleOutletAsync([FromQuery(Name = "d")] string? d, int outletId, int xa)
    {
        if (!Pick(d)) return Redirect("/field/ke-hoach");
        var s = await scope.CurrentAsync();
        var error = await plans.ToggleOutletAsync(s, Date, outletId);
        if (Request.Headers["HX-Request"] == "true")
            return await BlockAsync(s, xa) is { } b ? Partial("_OutletSuggestions", b with { Error = error }) : Content(error ?? "", "text/plain");
        if (error is null) return SeeOther($"/field/ke-hoach/ngay?d={Date:yyyy-MM-dd}");
        Error = error;
        await LoadAsync();
        return Page();
    }

    private IActionResult SeeOther(string url)
    {
        Response.Headers.Location = url;
        return StatusCode(StatusCodes.Status303SeeOther);
    }

    private bool Pick(string? d)
    {
        Today = clock.BusinessDate(clock.UtcNow);
        if (!DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) || date.DayOfWeek == DayOfWeek.Sunday) return false;
        var thisWeek = WeekMath.WeekStartOf(Today);
        var week = WeekMath.WeekStartOf(date);
        if (week != thisWeek && week != thisWeek.AddDays(7)) return false;
        Date = date;
        Editable = PlanService.IsEditable(date, Today);
        return true;
    }

    private async Task LoadAsync()
    {
        var s = await scope.CurrentAsync();
        var plan = await plans.MineAsync(s, WeekMath.WeekStartOf(Date));
        var day = plan?.Days.FirstOrDefault(x => x.Date == Date);
        Submitted = plan?.Status == PlanStatus.Submitted;
        Type = day?.DayType ?? PlanDayType.Field;
        var selected = day?.Communes.Select(c => c.CommuneId).ToList() ?? [];
        var check = await plans.CommunesByIdAsync(s, selected);
        var options = (await plans.CommuneOptionsAsync(s, null)).Where(o => !selected.Contains(o.Id)).ToList();
        Communes = new CommuneList(Date, check, options, null);
        var planned = day?.Outlets.Select(o => o.OutletId).ToHashSet() ?? [];
        foreach (var c in check)
            Blocks.Add(new OutletBlock(Date, c, await plans.SuggestOutletsAsync(s, c.Id, Today, 20), planned, Editable));
    }

    private async Task<OutletBlock?> BlockAsync(UserScope s, int communeId)
    {
        var plan = await plans.MineAsync(s, WeekMath.WeekStartOf(Date));
        var day = plan?.Days.FirstOrDefault(x => x.Date == Date);
        if (day is null || day.Communes.All(c => c.CommuneId != communeId)) return null;
        var commune = (await plans.CommunesByIdAsync(s, [communeId])).FirstOrDefault();
        if (commune is null) return null;
        return new OutletBlock(Date, commune, await plans.SuggestOutletsAsync(s, communeId, Today, 20), day.Outlets.Select(o => o.OutletId).ToHashSet(), Editable);
    }
}
