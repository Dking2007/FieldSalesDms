using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>A24 Xếp loại & KPI (BR-110, 113, 118, 146): tab của Đội ngũ tại /admin/doi-ngu/kpi.</summary>
[Collection(nameof(AppCollection))]
public class TeamKpiTests(AppFixture app)
{
    [Fact]
    public void BR110_year_score_weighted_by_working_days()
    {
        Assert.Equal(84.90m, KpiReadService.YearScore([(80m, 25), (90m, 24), (null, 0)]));
        Assert.Null(KpiReadService.YearScore([(null, 25)]));
    }

    [Fact]
    public async Task BR110_branch_score_is_working_day_weighted_mean_excluding_new_reps()
    {
        var b = await app.NewBranchAsync();
        var (r1, r2, r3) = (await app.NewRepAsync(b), await app.NewRepAsync(b), await app.NewRepAsync(b));
        await app.ScoreAsync(r1.Id, 2038, 10, 80, 25);
        await app.ScoreAsync(r2.Id, 2038, 10, 90, 24);
        await app.ScoreAsync(r3.Id, 2038, 10, 40, 10, isNew: true);
        var board = await app.AsAdminAsync<KpiReadService, MonthBoard>((k, s) => k.MonthBoardAsync(s, 2038, 10, b, null));
        Assert.Equal(84.90m, Assert.Single(board.Branches).Score);
    }

    [Fact]
    public async Task BR146_new_rep_not_ranked()
    {
        var b = await app.NewBranchAsync();
        var (r1, r2, r3) = (await app.NewRepAsync(b), await app.NewRepAsync(b), await app.NewRepAsync(b));
        await app.ScoreAsync(r1.Id, 2038, 9, 70, 25);
        await app.ScoreAsync(r2.Id, 2038, 9, 95, 25);
        await app.ScoreAsync(r1.Id, 2038, 10, 92, 25, kpis: ("K04", 101m));
        await app.ScoreAsync(r2.Id, 2038, 10, 81, 25);
        await app.ScoreAsync(r3.Id, 2038, 10, 99, 10, isNew: true);
        var board = await app.AsAdminAsync<KpiReadService, MonthBoard>((k, s) => k.MonthBoardAsync(s, 2038, 10, b, null));
        Assert.Equal([(r1.Id, (int?)1, (int?)1), (r2.Id, 2, -1), (r3.Id, null, null)], board.Rows.Select(r => (r.RepId, r.Rank, r.RankDelta)));
        Assert.Equal(101m, board.Rows[0].Scores["K04"]);
        Assert.Equal((2, 1, 0, 0), (board.GradeCounts["A"], board.GradeCounts["B"], board.GradeCounts["C"], board.GradeCounts["D"]));
        var onlyA = await app.AsAdminAsync<KpiReadService, MonthBoard>((k, s) => k.MonthBoardAsync(s, 2038, 10, b, "A"));
        Assert.Equal([r1.Id, r3.Id], onlyA.Rows.Select(r => r.RepId));
    }

    [Fact]
    public async Task BR110_cumulative_revenue_compared_with_same_period_last_year()
    {
        var s = await CreateAsync(app);
        var c = await app.AsAdminAsync<KpiReadService, CumulativeRevenue?>((k, us) => k.CumulativeAsync(us, Year, s.BranchId, MonthEnd));
        Assert.NotNull(c);
        Assert.Equal((7_500_000m, 5_600_000m), (c.Revenue, c.LastYear));
        Assert.Equal(133.9m, c.PctVsLastYear);
    }

    [Fact]
    public async Task BR118_team_page_admin_200_supervisor_denied_by_default()
    {
        var admin = await app.ClientAsync(M6Kit.Admin);
        var html = await admin.GetStringAsync("/admin/doi-ngu/kpi?thang=2038-10");
        Assert.Contains("Xếp loại &amp; KPI", html);
        Assert.Contains("Doanh thu", html);
        Assert.DoesNotMatch(@"\bK(0[1-9]|1[0-2])\b", html);
        Assert.DoesNotContain("chỉ tiêu", html, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/admin/doi-ngu/kpi?tab=nam&thang=2038-10")).StatusCode);

        var sup = await app.NewSupervisorAsync(await app.NewBranchAsync());
        M6Kit.AssertDenied(await (await app.ClientAsync(sup.PhoneNumber!)).GetAsync("/admin/doi-ngu/kpi"));
        M6Kit.AssertDenied(await (await app.ClientAsync(M6Kit.Analyst)).GetAsync("/admin/doi-ngu/kpi"));
    }

    [Fact]
    public async Task BR213_supervisor_granted_kpi_view_opens_on_own_branch_and_BR51_other_branch_is_selectable()
    {
        var (b1, b2) = (await app.NewBranchAsync(), await app.NewBranchAsync());
        var (mine, other) = (await app.NewRepAsync(b1), await app.NewRepAsync(b2));
        await app.ScoreAsync(mine.Id, 2038, 8, 88, 25);
        await app.ScoreAsync(other.Id, 2038, 8, 77, 25);
        var sup = await app.NewSupervisorAsync(b1);
        await app.GrantAsync(sup.Id, Perm.KpiView);
        var c = await app.ClientAsync(sup.PhoneNumber!);
        var html = await c.GetStringAsync("/admin/doi-ngu/kpi?thang=2038-08");
        Assert.Contains(mine.FullName, html);
        Assert.DoesNotContain(other.FullName, html);
        var all = await c.GetStringAsync("/admin/doi-ngu/kpi?thang=2038-08&ph=");
        Assert.Contains(mine.FullName, all);
        Assert.Contains(other.FullName, all);
        Assert.DoesNotContain(">Danh sách<", html); // danh sách đội ngũ vẫn chỉ của Trưởng phòng
    }

    [Fact]
    public async Task Team_excel_has_kpi_names_and_sum_formula()
    {
        var b = await app.NewBranchAsync();
        var r = await app.NewRepAsync(b);
        await app.ScoreAsync(r.Id, 2038, 7, 91.5m, 24, kpis: ("K01", 110m));
        var res = await (await app.ClientAsync(M6Kit.Admin)).GetAsync($"/admin/doi-ngu/kpi?thang=2038-07&ph={b}&handler=Excel");
        Assert.Equal(ExcelStyle.ContentType, res.Content.Headers.ContentType!.MediaType);
        using var book = new XLWorkbook(await res.Content.ReadAsStreamAsync());
        var sheet = book.Worksheet(1);
        var head = sheet.Row(5).CellsUsed().Select(c => c.GetString()).ToList();
        Assert.Contains("Doanh thu", head);
        Assert.DoesNotContain(head, h => h.StartsWith('K') && h.Length == 3);
        Assert.Equal(r.FullName, sheet.Cell(6, 2).GetString());
        Assert.Equal(91.5, sheet.Cell(6, 5).GetDouble());
        Assert.Equal(110, sheet.Cell(6, head.IndexOf("Doanh thu") + 1).GetDouble());
        Assert.StartsWith("SUM(", sheet.Cell(7, 4).FormulaA1);
        Assert.Equal("Times New Roman", sheet.Cell(6, 2).Style.Font.FontName);
    }
}
