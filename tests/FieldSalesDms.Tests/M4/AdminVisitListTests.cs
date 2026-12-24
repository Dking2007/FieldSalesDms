using System.Net;
using System.Text.RegularExpressions;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.M4.M4Data;

namespace FieldSalesDms.Tests.M4;

/// <summary>Phiếu đơn văn phòng (A3) và sửa sau chốt ngày (BR-41, BR-53, BR-54, BR-55).</summary>
[Collection(nameof(AppCollection))]
public class AdminVisitListTests(AppFixture app)
{
    private const string AdminPhone = "0912000001", AnalystPhone = "0912000003";
    private const string Url = "/admin/tra-cuu/phieu-don";

    private async Task<(AppUser Rep, int Visit, Product ProdA)> ClosedDay(int sold = 10, int received = 130)
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        var outlet = await app.NewOutletAtAsync(rep.Id);
        using (app.Clock.Freeze(Vn(16, 7))) await app.ReceiveAsync(rep, prodA.Id, received);
        var visit = await app.InsertVisitAsync(rep.Id, outlet, lines: [(prodA.Id, sold)], visitedAtUtc: Vn(16, 9));
        await app.CloseDayAsync(rep.Id, Today);
        return (rep, visit, prodA);
    }

    private async Task<string?> Correct(string phone, int visit, IReadOnlyList<VisitLineInput> lines, string? reason) =>
        await app.AsUser<VisitService, string?>(await app.UserIdAsync(phone), (v, s) => v.CorrectAfterCloseAsync(s, visit, new VisitCorrection(lines, null, null, null, null), reason));

    [Fact]
    public async Task A3_analyst_filters_by_date_and_flag_with_vietnamese_labels()
    {
        var rep = await app.NewRepAsync();
        var far = await app.NewOutletAtAsync(rep.Id, name: "Quán Xa Lắc");
        var near = await app.NewOutletAtAsync(rep.Id, name: "Quán Gần Gũi");
        var v = await app.InsertVisitAsync(rep.Id, far, visitedAtUtc: Vn(16, 9));
        await app.InsertVisitAsync(rep.Id, near, visitedAtUtc: Vn(16, 10));
        await app.Db(db => db.Visits.Where(x => x.Id == v).ExecuteUpdateAsync(x => x.SetProperty(y => y.Flags, VisitFlags.FarFromOutlet).SetProperty(y => y.DistanceMeters, 450).SetProperty(y => y.Latitude, 21.0).SetProperty(y => y.Longitude, 105.0)));
        using var _ = app.Clock.Freeze(Now);
        var html = await (await app.ClientAsync(AnalystPhone)).GetStringAsync($"{Url}?from=2026-12-16&to=2026-12-16&flag=FarFromOutlet&cv={rep.Id}");
        Assert.Contains("Quán Xa Lắc", html);
        Assert.DoesNotContain("Quán Gần Gũi", html);
        Assert.Contains("Xa điểm bán", html);
        var visible = Regex.Replace(html, "<[^>]*>", ""); // chỉ chữ hiển thị, bỏ thuộc tính (giá trị option, liên kết lọc)
        Assert.DoesNotContain("FarFromOutlet", visible);

        var detail = await (await app.ClientAsync(AnalystPhone)).GetStringAsync($"{Url}?handler=Detail&id={v}");
        Assert.Contains("Xa điểm, 450 m", detail);
    }

    [Fact]
    public async Task BR51_supervisor_list_opens_on_assigned_branch_and_opens_other_branch_visit()
    {
        var (a, b) = (await app.NewBranchAsync(), await app.NewBranchAsync());
        var (repA, repB) = (await app.NewRepAsync(a), await app.NewRepAsync(b));
        await app.InsertVisitAsync(repA.Id, await app.NewOutletAtAsync(repA.Id, name: "Quán Phân Hiệu A"), visitedAtUtc: Vn(16, 9));
        var vb = await app.InsertVisitAsync(repB.Id, await app.NewOutletAtAsync(repB.Id, name: "Quán Phân Hiệu B"), visitedAtUtc: Vn(16, 9));
        var sup = await app.NewSupervisorAsync(a);
        using var _ = app.Clock.Freeze(Now);
        var c = await app.ClientAsync(sup.UserName!);
        var html = await c.GetStringAsync(Url);
        Assert.Contains("Quán Phân Hiệu A", html);
        Assert.DoesNotContain("Quán Phân Hiệu B", html);
        Assert.Contains("Quán Phân Hiệu B", await c.GetStringAsync($"{Url}?phanHieu={b}"));
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"{Url}?handler=Detail&id={vb}")).StatusCode);
    }

    [Fact]
    public async Task BR55_rep_cannot_open_admin_visit_list()
    {
        var rep = await app.NewRepAsync();
        var r = await (await app.ClientAsync(rep.UserName!)).GetAsync(Url);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task BR41_analyst_corrects_closed_day_visit_with_reason()
    {
        var (rep, visit, prodA) = await ClosedDay();
        using var _ = app.Clock.Freeze(Vn(17, 9));
        Assert.Equal("Phải ghi lý do sửa", await Correct(AnalystPhone, visit, [new(prodA.Id, 8)], ""));
        Assert.Null(await Correct(AnalystPhone, visit, [new(prodA.Id, 8)], "Chuyên viên nhập nhầm số"));
        Assert.Equal(8, await app.Db(db => db.VisitLines.Where(l => l.VisitId == visit).Select(l => l.Quantity).SingleAsync()));
        Assert.Equal(122, (await app.OnHandAsync(rep.Id))[prodA.Id]);
        var log = await app.Db(db => db.AuditLogs.Where(l => l.Entity == "VisitLine" && l.Reason == "Chuyên viên nhập nhầm số").OrderByDescending(l => l.Id).FirstAsync());
        Assert.Contains("\"Quantity\":10", log.OldValues!.Replace(" ", ""));

        var detail = await (await app.ClientAsync(AnalystPhone)).GetStringAsync($"{Url}?handler=Detail&id={visit}");
        Assert.Contains("Lý do: Chuyên viên nhập nhầm số", detail);
        Assert.Contains("Sửa có lý do", detail);
    }

    [Fact]
    public async Task BR41_analyst_corrects_via_page_form()
    {
        var (rep, visit, prodA) = await ClosedDay();
        using var _ = app.Clock.Freeze(Vn(17, 9));
        var c = await app.ClientAsync(AdminPhone);
        var r = await TestHttp.PostFormAsync(c, $"{Url}?handler=Correct&id={visit}", new() { ["result"] = "Sold", [$"q_{prodA.Id}"] = "6", ["reason"] = "Đếm lại" });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("Đã sửa phiếu", await r.Content.ReadAsStringAsync());
        Assert.Equal(124, (await app.OnHandAsync(rep.Id))[prodA.Id]);
    }

    [Fact]
    public async Task BR54_supervisor_cannot_correct_closed_day_visit()
    {
        var (rep, visit, prodA) = await ClosedDay();
        var sup = await app.NewSupervisorAsync(app.BranchAId);
        using var _ = app.Clock.Freeze(Vn(17, 9));
        Assert.Equal("Chỉ Tổng hợp hoặc Trưởng phòng sửa được phiếu đã chốt",
            await app.AsUser<VisitService, string?>(sup.Id, (v, s) => v.CorrectAfterCloseAsync(s, visit, new VisitCorrection([new(prodA.Id, 8)], null, null, null, null), "Sửa")));
        var detail = await (await app.ClientAsync(sup.UserName!)).GetStringAsync($"{Url}?handler=Detail&id={visit}");
        Assert.DoesNotContain("Sửa có lý do", detail);
    }

    [Fact]
    public async Task BR41_correction_cannot_oversell()
    {
        var (_, visit, prodA) = await ClosedDay(received: 130);
        using var _ = app.Clock.Freeze(Vn(17, 9));
        // Phiếu đang tính 10 bao trong tồn nên sửa được tối đa 120 còn lại + 10 của chính phiếu
        Assert.Equal("Chỉ còn 130 bao Sản phẩm A.", await Correct(AnalystPhone, visit, [new(prodA.Id, 200)], "Sửa"));
        Assert.Equal(10, await app.Db(db => db.VisitLines.Where(l => l.VisitId == visit).Select(l => l.Quantity).SingleAsync()));
    }

    [Fact]
    public async Task BR41_correction_refused_when_month_closed_or_day_open()
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        using (app.Clock.Freeze(Vn(16, 7))) await app.ReceiveAsync(rep, prodA.Id, 50);
        var open = await app.InsertVisitAsync(rep.Id, await app.NewOutletAtAsync(rep.Id), lines: [(prodA.Id, 5)], visitedAtUtc: Vn(16, 9));
        using var _ = app.Clock.Freeze(Now);
        Assert.Equal("Ngày này chưa chốt, chuyên viên tự sửa được.", await Correct(AnalystPhone, open, [new(prodA.Id, 4)], "Sửa"));
        Assert.False(await app.AsUser<IPeriodLock, bool>(rep.Id, (p, _) => p.IsMonthClosedAsync(Today)));
    }

    [Fact]
    public async Task A5_sold_column_reflects_visits()
    {
        var branch = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(branch);
        var prodA = await app.NewProductAsync("Sản phẩm A");
        using (app.Clock.Freeze(Vn(16, 7))) await app.ReceiveAsync(rep, prodA.Id, 100);
        using var _ = app.Clock.Freeze(Now);
        Assert.Equal(SaveOutcome.Created, (await app.SaveVisitAsync(rep, Sold(await app.NewOutletAtAsync(rep.Id), await app.VisitPhotoAsync(rep.Id), (prodA.Id, 15)))).Outcome);
        var html = await (await app.ClientAsync(AdminPhone)).GetStringAsync($"/admin/hang-hoa?tab=luong-hang&phanHieu={branch}");
        var row = Regex.Match(html, $"<tr[^>]*>(?:(?!</tr>).)*{Regex.Escape(rep.FullName)}(?:(?!</tr>).)*</tr>", RegexOptions.Singleline).Value;
        Assert.Matches(">\\s*15\\s*<", row);
        Assert.Matches(">\\s*85\\s*<", row);
    }
}
