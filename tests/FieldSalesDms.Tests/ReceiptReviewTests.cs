using System.Net;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class ReceiptReviewTests(AppFixture app)
{
    private const string Url = "/admin/duyet-phieu-nhan";
    private const string AnalystPhone = "0912000003";

    private async Task<string?> Review(Guid userId, string role, int receiptId, bool passed, string? note)
    {
        await using var scope = app.ScopeAs(userId, role);
        var sp = scope.ServiceProvider;
        return await sp.GetRequiredService<StockService>().ReviewReceiptAsync(await sp.GetRequiredService<ScopeService>().CurrentAsync(), receiptId, passed, note);
    }

    private async Task<StockReceipt> Load(int id)
    {
        using var scope = app.Factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().StockReceipts.AsNoTracking().SingleAsync(r => r.Id == id);
    }

    private async Task<int> NewReceipt(AppUser? rep = null)
    {
        rep ??= await app.NewRepAsync();
        return await app.ReceiveAsync(rep, ((await app.NewProductAsync("Sản phẩm A")).Id, 100));
    }

    [Fact]
    public async Task BR24_analyst_marks_receipt_checked()
    {
        var id = await NewReceipt();
        var analyst = await app.UserIdAsync(AnalystPhone);
        Assert.Null(await Review(analyst, AppRoles.Analyst, id, true, null));
        var r = await Load(id);
        Assert.Equal(ReceiptCheckStatus.Checked, r.CheckStatus);
        Assert.Equal(analyst, r.CheckedById);
        Assert.NotNull(r.CheckedAtUtc);
    }

    [Fact]
    public async Task BR24_needs_supplement_requires_note()
    {
        var id = await NewReceipt();
        var analyst = await app.UserIdAsync(AnalystPhone);
        Assert.Equal("Ghi rõ cần bổ sung gì cho chuyên viên.", await Review(analyst, AppRoles.Analyst, id, false, "  "));
        Assert.Equal(ReceiptCheckStatus.Pending, (await Load(id)).CheckStatus);
        Assert.Null(await Review(analyst, AppRoles.Analyst, id, false, "Ảnh mờ, chụp lại"));
        var r = await Load(id);
        Assert.Equal(ReceiptCheckStatus.NeedsSupplement, r.CheckStatus);
        Assert.Equal("Ảnh mờ, chụp lại", r.CheckNote);
    }

    [Fact]
    public async Task BR24_only_pending_receipt_can_be_reviewed()
    {
        var id = await NewReceipt();
        var analyst = await app.UserIdAsync(AnalystPhone);
        Assert.Null(await Review(analyst, AppRoles.Analyst, id, true, null));
        Assert.Equal("Phiếu này đã được kiểm tra.", await Review(analyst, AppRoles.Analyst, id, false, "x"));
    }

    [Fact]
    public async Task BR54_supervisor_cannot_review_receipt()
    {
        var id = await NewReceipt();
        var sup = await app.UserIdAsync("0912000002");
        Assert.Equal("Chỉ Bộ phận tổng hợp hoặc Trưởng phòng được kiểm tra phiếu.", await Review(sup, AppRoles.Supervisor, id, true, null));

        var c = await app.ClientAsync("0912000002");
        Assert.Equal(HttpStatusCode.OK, (await c.GetAsync(Url)).StatusCode); // xem được
        var token = await TestHttp.TokenAsync(c, Url);
        var r = await c.PostAsync($"{Url}?handler=Review&id={id}", new FormUrlEncodedContent(new Dictionary<string, string> { ["passed"] = "true", ["__RequestVerificationToken"] = token }));
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery);
        Assert.Equal(ReceiptCheckStatus.Pending, (await Load(id)).CheckStatus);
    }

    [Fact]
    public async Task BR23_new_receipt_appears_in_pending_list()
    {
        var rep = await app.NewRepAsync();
        var id = await NewReceipt(rep);
        var c = await app.ClientAsync(AnalystPhone);
        var html = await c.GetStringAsync(Url);
        Assert.Contains(rep.FullName, html);
        Assert.Contains("Chờ kiểm tra", html);
        Assert.Contains("href=\"/admin/dieu-chinh-ton\"", html);

        var detail = await c.GetStringAsync($"{Url}?handler=Review&id={id}");
        Assert.Contains($"/photos/", detail);
        Assert.Contains("Đạt", detail);
        Assert.Contains("Cần bổ sung", detail);

        var token = await TestHttp.TokenAsync(c, Url);
        var post = await c.PostAsync($"{Url}?handler=Review&id={id}", new FormUrlEncodedContent(new Dictionary<string, string> { ["passed"] = "true", ["__RequestVerificationToken"] = token }));
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Equal(ReceiptCheckStatus.Checked, (await Load(id)).CheckStatus);
    }

    [Fact]
    public async Task BR24_review_writes_audit_log()
    {
        var id = await NewReceipt();
        var analyst = await app.UserIdAsync(AnalystPhone);
        Assert.Null(await Review(analyst, AppRoles.Analyst, id, true, null));
        var key = StockReceipt.Key((await Load(id)).ClientId);
        using var scope = app.Factory.Services.CreateScope();
        var log = await scope.ServiceProvider.GetRequiredService<AppDbContext>().AuditLogs
            .Where(l => l.Entity == "StockReceipt" && l.Key == key && l.Action == AuditAction.Update).SingleAsync();
        Assert.Contains("Checked", log.NewValues);
        Assert.Equal(analyst, log.UserId);
    }

    [Fact]
    public async Task Review_menu_link_points_to_real_page()
    {
        var html = await (await app.ClientAsync(AnalystPhone)).GetStringAsync("/admin/ho-so");
        Assert.Contains($"href=\"{Url}\"", html);
        Assert.Equal(HttpStatusCode.Redirect, (await (await app.ClientAsync("0912000004")).GetAsync(Url)).StatusCode);
    }
}
