using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.M7;

/// <summary>A22 Kiểm kê và đối chiếu tháng (văn phòng) và ký đối chiếu trên điện thoại (F14). Tháng 3/2024 theo demo, mỗi test một chuyên viên mới.</summary>
[Collection(nameof(AppCollection))]
public class CuoiThangPageTests(AppFixture app)
{
    private static readonly DateTime Now = Vn(2024, 4, 5, 9);
    private static readonly string Sign = "data:image/png;base64," + Convert.ToBase64String(TestImages.Png(200, 80));

    private async Task<MonthlySettlement> DraftAsync(SettlementDemo d)
    {
        using var _ = app.Clock.Freeze(Now);
        return await app.AsUser<SettlementService, MonthlySettlement>(await app.UserIdAsync(Analyst), (svc, _) => svc.CreateOrRefreshDraftAsync(d.Rep.Id, 2024, 3));
    }

    private async Task<string?> AnalystAsync(Func<SettlementService, UserScope, Task<string?>> act)
    {
        using var _ = app.Clock.Freeze(Now);
        return await app.AsUser(await app.UserIdAsync(Analyst), act);
    }

    [Fact]
    public async Task A22_month_page_shows_four_steps_and_rep_progress()
    {
        var d = await app.SettlementDemoAsync();
        var notCounted = await app.NewRepAsync();
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(Analyst);
        Assert.Contains("href=\"/admin/cuoi-thang\"", await c.GetStringAsync("/admin/ho-so"));
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/cuoi-thang"));  // mặc định tháng trước = 03/2024
        foreach (var step in new[] { "Kiểm kê", "Đối chiếu tháng", "Báo cáo mẫu giấy", "Chốt sổ" }) Assert.Contains(step, html);
        Assert.Contains("Kiểm kê và đối chiếu tháng 3", html);
        Assert.Contains(d.Rep.FullName, html);
        Assert.Contains(notCounted.FullName, html);
        Assert.Contains("Có chênh lệch", html);   // bản nháp tự lập từ kiểm kê, lệch −2
        Assert.Contains("Chưa kiểm kê", html);
        Assert.DoesNotContain("BR-", html);
    }

    [Fact]
    public async Task A22_detail_shows_lines_and_actions_by_status()
    {
        var d = await app.SettlementDemoAsync();
        var st = await DraftAsync(d);
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(Analyst);
        var url = $"/admin/cuoi-thang/doi-chieu/{st.Id}";
        var html = WebUtility.HtmlDecode(await c.GetStringAsync(url));
        Assert.Contains("Lập điều chỉnh", html);
        Assert.Contains("Yêu cầu giải trình", html);
        Assert.Contains("−2", html);
        Assert.Contains("Tồn đầu (tạm)", html);
        Assert.DoesNotContain(">Duyệt<", html);

        var r = await TestHttp.PostFormAsync(c, $"{url}?handler=Correct", [], url);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal(1, await app.Db(db => db.StockAdjustments.CountAsync(a => a.MonthlySettlementId == st.Id)));
        r = await TestHttp.PostFormAsync(c, $"{url}?handler=Send", [], url);
        Assert.Contains("Cần giải trình chênh lệch.", WebUtility.HtmlDecode(await r.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task A22_supervisor_read_only()
    {
        var d = await app.SettlementDemoAsync();
        var st = await DraftAsync(d);
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(Supervisor);
        var url = $"/admin/cuoi-thang/doi-chieu/{st.Id}";
        var html = WebUtility.HtmlDecode(await c.GetStringAsync(url));
        Assert.Contains(d.Rep.FullName, html);
        Assert.DoesNotContain("Lập điều chỉnh", html);
        var r = await TestHttp.PostFormAsync(c, $"{url}?handler=Approve", [], url);
        Assert.Equal(HttpStatusCode.Forbidden, r.StatusCode);

        var rep = await app.ClientAsync(d.Rep.PhoneNumber!);
        Assert.NotEqual(HttpStatusCode.OK, (await rep.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task F14_rep_signs_waiting_settlement()
    {
        var d = await app.SettlementDemoAsync();
        var st = await DraftAsync(d);
        await AnalystAsync(async (svc, s) => (await svc.CreateCorrectionAsync(s, st.Id)).Error);
        await AnalystAsync((svc, s) => svc.SaveExplanationAsync(s, st.Id, "Rách vỏ 2 bao"));
        Assert.Null(await AnalystAsync((svc, s) => svc.SendToRepAsync(s, st.Id)));

        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(d.Rep.PhoneNumber!);
        Assert.Contains("Đối chiếu tháng 03/2024 chờ bạn ký xác nhận.", WebUtility.HtmlDecode(await c.GetStringAsync("/field")));
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/field/kiem-ke"));
        Assert.Contains("Chờ bạn ký xác nhận", html);
        Assert.Contains("Ký xác nhận", html);
        Assert.Contains("lệch −2", html);

        var r = await TestHttp.PostFormAsync(c, $"/field/kiem-ke?handler=Sign&id={st.Id}", new() { ["Signature"] = Sign, ["thang"] = "2024-03" }, "/field/kiem-ke?thang=2024-03");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal(SettlementStatus.Signed, await app.Db(db => db.MonthlySettlements.Where(x => x.Id == st.Id).Select(x => x.Status).SingleAsync()));
    }

    [Fact]
    public async Task A22_export_settlement_excel()
    {
        var d = await app.SettlementDemoAsync();
        var st = await DraftAsync(d);
        var p1Name = await app.Db(db => db.Products.Where(p => p.Id == d.P1).Select(p => p.Name).SingleAsync());
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(Analyst);
        var r = await c.GetAsync($"/admin/cuoi-thang/doi-chieu/{st.Id}?handler=Excel");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        using var book = new XLWorkbook(await r.Content.ReadAsStreamAsync());
        var sheet = book.Worksheet(1);
        var row = sheet.RowsUsed().Single(x => x.Cell(1).GetString() == p1Name);
        Assert.Equal("Tồn sổ sách", sheet.Cell(7, 6).GetString());
        Assert.Equal(92, row.Cell(6).GetValue<int>());
        Assert.Equal(-2, row.Cell(8).GetValue<int>());
    }
}
