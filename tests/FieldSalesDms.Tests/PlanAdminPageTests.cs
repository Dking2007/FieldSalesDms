using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using ClosedXML.Excel;
using static FieldSalesDms.Tests.PlanKit;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class PlanAdminPageTests(AppFixture app)
{
    private const string Url = "/admin/ke-hoach?tuan=2026-12-21";

    /// <summary>
    /// Phân hiệu mới với 3 chuyên viên: X trình đúng hạn rồi sửa Thứ Năm (Tân Hương → Tân Lập), Y trình trễ, Z chưa lập. Giám sát chỉ phân hiệu này.
    /// </summary>
    private async Task<(int Branch, AppUser X, AppUser Y, AppUser Z, AppUser Sup, string TanHuong, string FieldSales)> Scenario()
    {
        var branch = await app.NewBranchAsync();
        var (x, y, z) = (await app.NewRepAsync(branch), await app.NewRepAsync(branch), await app.NewRepAsync(branch));
        var sup = await app.NewSupervisorAsync(branch);
        var (c, tanHuong, tanLap) = (await app.NewCommuneAsync(), await app.NewCommuneAsync("Tân Hương"), await app.NewCommuneAsync("Tân Lập"));
        var o = await app.NewOutletAsync("Tạp hóa X", rep: x.Id, communeId: c);
        using (app.Clock.Freeze(Vn(12, 20, 20, 30)))
        {
            await app.FillWeek(x, W52, c);
            await app.ToggleOk(x, D(22), o);
            await app.SetDayOk(x, D(23), PlanDayType.Restock);
            await app.SetDayOk(x, D(24), PlanDayType.Field, tanHuong);
            await app.FillWeek(y, W52, c);
            Assert.Null(await app.PlanAs(x, (p, s) => p.SubmitAsync(s, W52)));
        }
        using (app.Clock.Freeze(Vn(12, 21, 7, 10)))
            Assert.Null(await app.PlanAs(y, (p, s) => p.SubmitAsync(s, W52)));
        using (app.Clock.Freeze(Vn(12, 22)))
            await app.SetDayOk(x, D(24), PlanDayType.Field, tanLap);
        return (branch, x, y, z, sup, await app.CommuneName(tanHuong), await app.CommuneName(tanLap));
    }

    [Fact]
    public async Task Plans_menu_link_points_to_real_page()
    {
        var html = await (await app.ClientAsync("0912000002")).GetStringAsync("/admin");
        Assert.Contains("href=\"/admin/ke-hoach\"", html);
        Assert.DoesNotContain("href=\"/admin/s/ke-hoach\"", html);
    }

    [Fact]
    public async Task BR15_grid_shows_status_and_changed_marker()
    {
        var (branch, x, y, z, sup, _, tanLap) = await Scenario();
        var grid = await app.PlanAs(sup, (p, s) => p.GetWeekGridAsync(s, W52, branch));
        Assert.Equal(3, grid.Rows.Count);
        Assert.Equal((2, 1, 1, 1), (grid.SubmittedCount, grid.LateCount, grid.NotSubmittedCount, grid.ChangedDayCount));
        var rx = grid.Rows.Single(r => r.RepId == x.Id);
        Assert.True(rx.Cells.Single(c => c.Date == D(24)).ChangedAfterSubmit);
        Assert.Equal(1, rx.TotalVisits);
        Assert.Null(grid.Rows.Single(r => r.RepId == z.Id).PlanId);
        Assert.True(grid.Rows.Single(r => r.RepId == y.Id).IsLate);

        var html = await (await app.ClientAsync(sup.UserName!)).GetStringAsync(Url);
        Assert.Contains("Kế hoạch tuần 52, từ 21 đến 26/12", html);
        Assert.Contains("Trình trễ, Thứ Hai 07:10", html);
        Assert.Contains("Đã trình Chủ nhật 20:30", html);
        Assert.Contains("Chưa lập", html);
        Assert.Contains("Chưa có kế hoạch. Số điện thoại", html);
        Assert.Contains("đã đổi", html);
        Assert.Contains(tanLap, html);
        Assert.Contains("Nhận hàng", html);
    }

    [Fact]
    public async Task BR13_BR220_admin_plan_page_has_no_approve_or_note()
    {
        var (_, x, _, _, sup, _, _) = await Scenario();
        var c = await app.ClientAsync(sup.UserName!);
        var id = (await app.LoadPlan(x.Id, W52)).Id;
        foreach (var html in new[] { await c.GetStringAsync(Url), await c.GetStringAsync($"/admin/ke-hoach?handler=Detail&planId={id}") })
        {
            Assert.DoesNotContain("Duyệt", html);
            Assert.DoesNotContain("Đã duyệt", html);
            Assert.DoesNotContain("Nhận xét", html);
            Assert.DoesNotContain("name=\"note\"", html);
        }
    }

    [Fact]
    public async Task BR14_detail_shows_both_submitted_and_current()
    {
        var (_, x, _, _, sup, tanHuong, tanLap) = await Scenario();
        var id = (await app.LoadPlan(x.Id, W52)).Id;
        var html = await (await app.ClientAsync(sup.UserName!)).GetStringAsync($"/admin/ke-hoach?handler=Detail&planId={id}");
        var row = html[html.IndexOf("Thứ Năm 24/12", StringComparison.Ordinal)..];
        row = row[..row.IndexOf("</tr>", StringComparison.Ordinal)];
        Assert.Contains(tanHuong, row);
        Assert.Contains(tanLap, row);
        Assert.Contains("đã đổi", row);
        Assert.Contains("Đã sửa 1 lần sau khi trình", html);
        Assert.Contains("Bản trình", html);
        Assert.Contains("Hiện tại", html);
    }

    [Fact]
    public async Task BR51_grid_opens_on_assigned_branch_and_other_branch_plan_opens()
    {
        var (branch, x, _, _, _, _, _) = await Scenario();
        var other = await app.NewSupervisorAsync(app.BranchBId);
        var c = await app.ClientAsync(other.UserName!);
        Assert.DoesNotContain(x.FullName, await c.GetStringAsync(Url));
        Assert.Contains(x.FullName, await c.GetStringAsync(Url + "&phanHieu=" + branch));
        var id = (await app.LoadPlan(x.Id, W52)).Id;
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync($"/admin/ke-hoach?handler=Detail&planId={id}")).StatusCode);
        var export = await c.GetAsync($"/admin/ke-hoach?handler=Export&tuan=2026-12-21&chuyenVien={x.Id}");
        Assert.Equal(HttpStatusCode.OK, export.StatusCode);
    }

    [Fact]
    public async Task BR15_all_office_roles_can_view_and_rep_cannot()
    {
        foreach (var phone in new[] { "0912000001", "0912000002", "0912000003", "0912000006" })
            Assert.Equal(HttpStatusCode.OK, (await (await app.ClientAsync(phone)).GetAsync(Url)).StatusCode);
        var r = await (await app.ClientAsync("0912000004")).GetAsync(Url);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task BR15_export_whole_grid_and_one_rep()
    {
        var (branch, x, _, z, sup, tanHuong, tanLap) = await Scenario();
        var c = await app.ClientAsync(sup.UserName!);

        var all = await c.GetAsync($"/admin/ke-hoach?handler=Export&tuan=2026-12-21&phanHieu={branch}");
        Assert.Equal(HttpStatusCode.OK, all.StatusCode);
        Assert.Equal("KeHoachTuan52_2026-12-21.xlsx", all.Content.Headers.ContentDisposition!.FileNameStar ?? all.Content.Headers.ContentDisposition.FileName!.Trim('"'));
        using (var book = new XLWorkbook(await all.Content.ReadAsStreamAsync()))
        {
            var sheet = book.Worksheets.First();
            Assert.Equal(["Chuyên viên", "Phân hiệu", "Điện thoại", "Thứ Hai 21/12", "Thứ Ba 22/12", "Thứ Tư 23/12", "Thứ Năm 24/12", "Thứ Sáu 25/12", "Thứ Bảy 26/12", "Tổng lượt ghé", "Trạng thái"],
                Enumerable.Range(1, 11).Select(i => sheet.Cell(1, i).GetString()));
            Assert.Equal(4, sheet.LastRowUsed()!.RowNumber());
            var rx = sheet.RowsUsed().Single(r => r.Cell(1).GetString() == x.FullName);
            Assert.Contains("1 điểm", rx.Cell(5).GetString());
            Assert.Equal("Nhận hàng", rx.Cell(6).GetString());
            Assert.Equal(tanLap, rx.Cell(7).GetString());
            Assert.Equal(1, rx.Cell(10).GetValue<int>());
            Assert.StartsWith("Đã trình", rx.Cell(11).GetString());
            Assert.Equal("Chưa lập", sheet.RowsUsed().Single(r => r.Cell(1).GetString() == z.FullName).Cell(11).GetString());
        }

        var one = await c.GetAsync($"/admin/ke-hoach?handler=Export&tuan=2026-12-21&chuyenVien={x.Id}");
        Assert.Equal(HttpStatusCode.OK, one.StatusCode);
        using (var book = new XLWorkbook(await one.Content.ReadAsStreamAsync()))
        {
            var sheet = book.Worksheets.First();
            Assert.Equal("Ngày", sheet.Cell(1, 1).GetString());
            Assert.Equal(7, sheet.LastRowUsed()!.RowNumber());
            Assert.Equal("Thứ Năm 24/12", sheet.Cell(5, 1).GetString());
            Assert.Equal(tanLap, sheet.Cell(5, 2).GetString());
            Assert.Equal("Lúc trình: " + tanHuong, sheet.Cell(5, 4).GetString());
            Assert.Equal("", sheet.Cell(4, 4).GetString());
        }
    }

    [Fact]
    public async Task M3_acceptance_copy_submit_edit_wednesday_then_supervisor_sees_both()
    {
        var branch = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(branch);
        var sup = await app.NewSupervisorAsync(branch);
        var (tanLap, vuLang) = (await app.NewCommuneAsync("Tân Lập"), await app.NewCommuneAsync("Vũ Lăng"));
        using (app.Clock.Freeze(Vn(12, 13)))
            await app.FillWeek(rep, D(14), tanLap);

        var phone = await app.ClientAsync(rep.UserName!);
        using (app.Clock.Freeze(Vn(12, 20, 20, 30)))
        {
            Assert.Equal(HttpStatusCode.SeeOther, (await TestHttp.PostFormAsync(phone, "/field/ke-hoach?handler=Copy&tuan=2026-12-21", [], "/field/ke-hoach")).StatusCode);
            Assert.Equal(HttpStatusCode.SeeOther, (await TestHttp.PostFormAsync(phone, "/field/ke-hoach?handler=Submit&tuan=2026-12-21", [], "/field/ke-hoach")).StatusCode);
        }
        using var _ = app.Clock.Freeze(Vn(12, 22));
        var edit = await TestHttp.PostFormAsync(phone, "/field/ke-hoach/ngay?handler=Save&d=2026-12-23",
            new() { ["type"] = "Field", ["communeIds"] = vuLang.ToString() }, "/field/ke-hoach/ngay?d=2026-12-23");
        Assert.Equal(HttpStatusCode.SeeOther, edit.StatusCode);
        Assert.Contains("Đã sửa sau khi trình", await phone.GetStringAsync("/field/ke-hoach?tuan=2026-12-21"));

        var office = await app.ClientAsync(sup.UserName!);
        var grid = await office.GetStringAsync(Url);
        Assert.Contains("đã đổi", grid);
        var id = (await app.LoadPlan(rep.Id, W52)).Id;
        var detail = await office.GetStringAsync($"/admin/ke-hoach?handler=Detail&planId={id}");
        var row = detail[detail.IndexOf("Thứ Tư 23/12", StringComparison.Ordinal)..];
        row = row[..row.IndexOf("</tr>", StringComparison.Ordinal)];
        Assert.Contains(await app.CommuneName(tanLap), row);
        Assert.Contains(await app.CommuneName(vuLang), row);
    }
}
