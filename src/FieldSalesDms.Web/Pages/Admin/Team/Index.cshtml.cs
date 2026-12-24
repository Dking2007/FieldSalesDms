using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Admin.Team;

/// <summary>Đội ngũ (BR-217), chỉ Trưởng phòng.</summary>
public class IndexModel(TeamService team, ScopeService scope) : PageModel
{
    public static readonly IReadOnlyDictionary<string, string> GradeColors = new Dictionary<string, string> { ["A"] = "#15803D", ["B"] = "#2A55BD", ["C"] = "#B45309", ["D"] = "#B91C1C" };

    [BindProperty(SupportsGet = true, Name = "tinh")] public int? ProvinceId { get; set; }
    [BindProperty(SupportsGet = true, Name = "loc")] public string? Filter { get; set; }
    [BindProperty(SupportsGet = true, Name = "q")] public string? Q { get; set; }
    public List<TeamMember> All { get; private set; } = [];
    public List<TeamMember> Shown { get; private set; } = [];
    public bool Filtered => ProvinceId is not null || !string.IsNullOrEmpty(Filter) || !string.IsNullOrWhiteSpace(Q);

    public string Link(int? province, string? filter) => "/admin/doi-ngu" + QueryString.Create(
        new Dictionary<string, string?> { ["tinh"] = province?.ToString(), ["loc"] = filter, ["q"] = Q }.Where(x => !string.IsNullOrWhiteSpace(x.Value)));

    public async Task<IActionResult> OnGetAsync()
    {
        var s = await scope.CurrentAsync();
        if (s.Role != AppRoles.Admin) return Forbid();
        All = await team.AllAsync(s);
        Shown = TeamService.Pick(All, ProvinceId, false, Q, Filter);
        ViewData[PageChrome.SubNav] = NavMenu.TeamTabs(s);
        return Page();
    }
}
