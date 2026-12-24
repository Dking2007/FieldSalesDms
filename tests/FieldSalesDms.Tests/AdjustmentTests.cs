using System.Net;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class AdjustmentTests(AppFixture app)
{
    private const string Url = "/admin/dieu-chinh-ton";
    private const string AnalystPhone = "0912000003";

    private async Task<ServiceResult<StockAdjustment>> Adjust(Guid userId, string role, Guid repId, string note, params (int Product, int Qty)[] lines) =>
        await Adjust(userId, role, new NewAdjustment(Guid.NewGuid(), repId, AdjustmentReason.CountCorrection, note, lines.Select(l => new AdjustmentLineInput(l.Product, l.Qty)).ToList()));

    private async Task<ServiceResult<StockAdjustment>> Adjust(Guid userId, string role, NewAdjustment input)
    {
        await using var scope = app.ScopeAs(userId, role);
        var sp = scope.ServiceProvider;
        return await sp.GetRequiredService<StockService>().CreateAdjustmentAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(), input);
    }

    private async Task<int> OnHand(Guid rep, int product)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<StockService>().GetOnHandAsync(rep, product);
    }

    private async Task<int> Count(Guid rep)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().StockAdjustments.CountAsync(a => a.RepId == rep);
    }

    private async Task<(AppUser Rep, Product ProdA, Guid Analyst)> Setup(int qty)
    {
        var rep = await app.NewRepAsync();
        var prodA = await app.NewProductAsync("Sản phẩm A");
        if (qty > 0) await app.ReceiveAsync(rep, (prodA.Id, qty));
        return (rep, prodA, await app.UserIdAsync(AnalystPhone));
    }

    [Fact]
    public async Task BR26_adjustment_changes_on_hand()
    {
        var (rep, prodA, analyst) = await Setup(100);
        var r = await Adjust(analyst, AppRoles.Analyst, rep.Id, "Đếm thiếu", (prodA.Id, -5));
        Assert.True(r.Ok, r.Error);
        Assert.Equal(95, await OnHand(rep.Id, prodA.Id));
        Assert.Equal(analyst, r.Value!.CreatedById);
    }

    [Fact]
    public async Task BR26_note_is_required()
    {
        var (rep, prodA, analyst) = await Setup(100);
        var r = await Adjust(analyst, AppRoles.Analyst, rep.Id, "  ", (prodA.Id, -5));
        Assert.Equal("Ghi lý do điều chỉnh.", r.Errors["Note"]);
        Assert.Equal("Chưa nhập số bao cần thêm hoặc bớt.", (await Adjust(analyst, AppRoles.Analyst, rep.Id, "x", (prodA.Id, 0))).Error);
        Assert.Equal(0, await Count(rep.Id));
    }

    [Fact]
    public async Task BR26_adjustment_cannot_make_on_hand_negative()
    {
        var (rep, prodA, analyst) = await Setup(3);
        var r = await Adjust(analyst, AppRoles.Analyst, rep.Id, "Hỏng", (prodA.Id, -5));
        Assert.Equal("Chỉ còn 3 bao Sản phẩm A, không bớt được 5.", r.Error);
        Assert.Equal(0, await Count(rep.Id));
        Assert.Equal(3, await OnHand(rep.Id, prodA.Id));
    }

    [Fact]
    public async Task BR26_parallel_negative_adjustments_cannot_drive_on_hand_below_zero()
    {
        var (rep, prodA, analyst) = await Setup(100);
        var results = await Task.WhenAll(
            Task.Run(() => Adjust(analyst, AppRoles.Analyst, rep.Id, "Mất", (prodA.Id, -60))),
            Task.Run(() => Adjust(analyst, AppRoles.Analyst, rep.Id, "Mất", (prodA.Id, -60))));
        Assert.Equal(1, results.Count(r => r.Ok));
        Assert.Equal(40, await OnHand(rep.Id, prodA.Id));
    }

    [Fact]
    public async Task BR199_same_adjustment_client_id_twice_creates_one()
    {
        var (rep, prodA, analyst) = await Setup(100);
        var input = new NewAdjustment(Guid.NewGuid(), rep.Id, AdjustmentReason.Damaged, "Rách vỏ", [new(prodA.Id, -2)]);
        var (a, b) = (await Adjust(analyst, AppRoles.Analyst, input), await Adjust(analyst, AppRoles.Analyst, input));
        Assert.Equal(a.Value!.Id, b.Value!.Id);
        Assert.Equal(98, await OnHand(rep.Id, prodA.Id));
    }

    [Fact]
    public async Task BR54_rep_and_supervisor_cannot_adjust()
    {
        var (rep, prodA, _) = await Setup(100);
        const string msg = "Chỉ Bộ phận tổng hợp hoặc Trưởng phòng được lập phiếu điều chỉnh.";
        Assert.Equal(msg, (await Adjust(rep.Id, AppRoles.Rep, rep.Id, "x", (prodA.Id, -1))).Error);
        Assert.Equal(msg, (await Adjust(await app.UserIdAsync("0912000002"), AppRoles.Supervisor, rep.Id, "x", (prodA.Id, -1))).Error);
        Assert.Equal(0, await Count(rep.Id));

        var sup = await app.ClientAsync("0912000002");
        var page = await sup.GetAsync(Url);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.DoesNotContain("Lưu phiếu", await page.Content.ReadAsStringAsync());
        var token = await TestHttp.TokenAsync(sup, Url);
        var post = await sup.PostAsync(Url, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["ClientId"] = Guid.NewGuid().ToString(), ["RepId"] = rep.Id.ToString(), ["Reason"] = "Damaged", ["Note"] = "x",
            ["Lines[0].ProductId"] = prodA.Id.ToString(), ["Lines[0].Quantity"] = "-1", ["__RequestVerificationToken"] = token,
        }));
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.StartsWith("/account/access-denied", post.Headers.Location!.PathAndQuery);
    }

    [Fact]
    public async Task BR51_supervisor_of_other_branch_sees_rep_adjustments()
    {
        var (rep, prodA, analyst) = await Setup(100);
        Assert.True((await Adjust(analyst, AppRoles.Analyst, rep.Id, "Đếm thiếu ở " + rep.FullName, (prodA.Id, -1))).Ok);
        var supB = await app.NewSupervisorAsync(app.BranchBId);
        var html = await (await app.ClientAsync(supB.UserName!)).GetStringAsync(Url);
        Assert.Contains(rep.FullName, html);
        Assert.Contains(rep.FullName, await (await app.ClientAsync(AnalystPhone)).GetStringAsync(Url));
    }

    [Fact]
    public async Task BR61_adjustment_writes_audit_log_with_reason()
    {
        var (rep, prodA, analyst) = await Setup(100);
        var r = await Adjust(analyst, AppRoles.Analyst, rep.Id, "Đếm thiếu", (prodA.Id, -5));
        using var scope = app.Factory.Services.CreateScope();
        var log = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs
            .Where(l => l.Entity == "StockAdjustment" && l.Key == r.Value!.AuditKey).SingleAsync();
        Assert.Equal("Đếm thiếu", log.Reason);
        Assert.Equal(AuditAction.Insert, log.Action);
    }

    [Fact]
    public async Task BR26_analyst_adjusts_through_page()
    {
        var (rep, prodA, _) = await Setup(100);
        var c = await app.ClientAsync(AnalystPhone);
        var form = await c.GetStringAsync($"{Url}?repId={rep.Id}");
        Assert.Contains("đang giữ 100 bao", form);
        Assert.Contains("Lệch kiểm kê", form);
        var token = await TestHttp.TokenAsync(c, Url);
        var fields = new Dictionary<string, string>
        {
            ["ClientId"] = Guid.NewGuid().ToString(), ["RepId"] = rep.Id.ToString(), ["Reason"] = "CountCorrection", ["Note"] = "",
            ["Lines[0].ProductId"] = prodA.Id.ToString(), ["Lines[0].Quantity"] = "-5", ["__RequestVerificationToken"] = token,
        };
        var bad = await c.PostAsync(Url, new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.OK, bad.StatusCode);
        Assert.Contains("Ghi lý do điều chỉnh.", await bad.Content.ReadAsStringAsync());
        fields["Note"] = "Đếm thiếu";
        var ok = await c.PostAsync(Url, new FormUrlEncodedContent(fields));
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        Assert.Equal(95, await OnHand(rep.Id, prodA.Id));
    }
}
