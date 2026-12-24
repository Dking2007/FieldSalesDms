using System.Net;
using System.Security.Claims;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests.M8;

/// <summary>A14 Nhật ký sửa đổi: lọc, trang, chữ dễ đọc, xuất Excel, ai thấy dòng nào (BR-118, BR-165, BR-213).</summary>
[Collection(nameof(AppCollection))]
public class AuditPageTests(AppFixture app)
{
    private async Task AddLogs(params AuditLog[] logs)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.AuditLogs.AddRange(logs);
        await db.SaveChangesAsync();
    }

    private static AuditLog Log(Guid user, string entity, string key, DateTime at, string? oldJson = null, string? newJson = null, string? reason = null) => new()
    {
        AtUtc = at, UserId = user, Entity = entity, Key = key, Action = AuditAction.Update, OldValues = oldJson ?? "{}", NewValues = newJson ?? "{}", Reason = reason,
    };

    private async Task Grant(Guid userId, string perm)
    {
        using var scope = app.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.UserPermissions.Add(new UserPermission { UserId = userId, Permission = perm, Granted = true, Reason = "Thử", CreatedAtUtc = DateTime.UtcNow, CreatedById = await app.UserIdAsync("0912000001") });
        await db.SaveChangesAsync();
    }

    private async Task<PagedList<AuditRow>> Query(Guid viewer, string role, AuditFilter f)
    {
        await using var scope = app.ScopeAs(viewer, role);
        var http = scope.ServiceProvider.GetRequiredService<Microsoft.AspNetCore.Http.IHttpContextAccessor>().HttpContext!;
        return await scope.ServiceProvider.GetRequiredService<AuditQueryService>().QueryAsync(f, http.User);
    }

    private DateOnly Today => app.Clock.BusinessDate(app.Clock.UtcNow);

    [Fact]
    public async Task A14_filters_by_date_user_and_group()
    {
        var who = await app.NewUserAsync(AppRoles.Supervisor);
        var now = app.Clock.UtcNow;
        await AddLogs(
            Log(who.Id, nameof(Setting), "CheckInRadiusMeters", now, """{"Value":"200"}""", """{"Value":"250"}"""),
            Log(who.Id, nameof(Visit), "1", now.AddDays(-1), """{"Note":"a"}""", """{"Note":"b"}"""),
            Log(who.Id, nameof(Setting), "BackfillMaxDays", now.AddDays(-10), """{"Value":"2"}""", """{"Value":"3"}"""));
        var admin = await app.UserIdAsync("0912000001");

        var all = await Query(admin, AppRoles.Admin, new AuditFilter(Today.AddDays(-30), Today, who.Id));
        Assert.Equal(3, all.Total);
        var week = await Query(admin, AppRoles.Admin, new AuditFilter(Today.AddDays(-6), Today, who.Id));
        Assert.Equal(2, week.Total);
        var r = Assert.Single((await Query(admin, AppRoles.Admin, new AuditFilter(Today.AddDays(-6), Today, who.Id, AuditGroup.Setting))).Items);
        Assert.Equal("Cấu hình và quyền", r.GroupLabel);
        Assert.Equal("Sửa cấu hình: Bán kính tính là đúng vị trí điểm bán", r.What);
        Assert.Equal(("Giá trị", "200", "250"), (r.Field, r.OldValue, r.NewValue));
        var doc = Assert.Single((await Query(admin, AppRoles.Admin, new AuditFilter(Today.AddDays(-6), Today, who.Id, AuditGroup.Document))).Items);
        Assert.Equal("Sửa phiếu đơn: số 1", doc.What);
    }

    [Fact]
    public async Task A14_pages_25_rows()
    {
        var who = await app.NewUserAsync(AppRoles.Supervisor);
        var now = app.Clock.UtcNow;
        await AddLogs(Enumerable.Range(0, 40).Select(i => Log(who.Id, nameof(Setting), "BackfillMaxDays", now.AddSeconds(-i))).ToArray());
        var admin = await app.UserIdAsync("0912000001");
        var p1 = await Query(admin, AppRoles.Admin, new AuditFilter(Today, Today, who.Id));
        Assert.Equal((40, 25, 2), (p1.Total, p1.Items.Count, p1.Pages));
        var p2 = await Query(admin, AppRoles.Admin, new AuditFilter(Today, Today, who.Id, Page: 2));
        Assert.Equal(15, p2.Items.Count);

        var c = await app.ClientAsync("0912000001");
        var html = await c.GetStringAsync($"/admin/audit?nguoi={who.Id}&p=2");
        Assert.Contains("Trang 2 / 2", html);
        Assert.Contains("Hôm nay, ", html);
    }

    [Fact]
    public async Task A14_merges_repeated_rows_on_screen_but_not_in_excel()
    {
        var who = await app.NewUserAsync(AppRoles.Supervisor);
        var at = app.Clock.UtcNow;
        at = at.AddTicks(-(at.Ticks % TimeSpan.TicksPerMinute)); // đầu phút, để các dòng không rơi sang phút khác
        await AddLogs(Enumerable.Range(0, 3).Select(i => Log(who.Id, nameof(Setting), "BackfillMaxDays", at, $$"""{"Value":"{{i}}"}""", $$"""{"Value":"{{i + 1}}"}""", "Lần " + i))
            .Append(Log(who.Id, nameof(Setting), "BackfillMaxDays", at.AddMinutes(-5), """{"Value":"7"}""", """{"Value":"9"}""")).ToArray());

        var c = await app.ClientAsync("0912000001");
        var html = await c.GetStringAsync($"/admin/audit?nguoi={who.Id}");
        Assert.Contains("Xem 3 mục", html);
        Assert.Equal(3, html.Split("Lý do: Lần ").Length - 1);
        Assert.Equal(2, html.Split("class=\"num nw\"").Length - 1);

        using var book = new XLWorkbook(new MemoryStream(await c.GetByteArrayAsync($"/admin/audit?handler=Export&nguoi={who.Id}")));
        Assert.Equal(5, book.Worksheet(1).LastRowUsed()!.RowNumber());
    }

    [Fact]
    public async Task A14_describes_changes_in_vietnamese_without_codes()
    {
        var who = await app.NewUserAsync(AppRoles.Analyst);
        await AddLogs(Log(who.Id, nameof(SupplementRequest), "77", app.Clock.UtcNow,
            """{"CheckCode":"LocationUnexplained","Status":"Open"}""", """{"CheckCode":"MissingPhoto","Status":"Closed"}""", "Đổi loại"));
        var c = await app.ClientAsync("0912000001");
        var html = await c.GetStringAsync($"/admin/audit?nguoi={who.Id}");
        Assert.Contains("Thiếu ảnh check-in", html);
        Assert.Contains("Sai vị trí, chưa giải trình", html);
        Assert.Contains("Yêu cầu bổ sung", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("MissingPhoto", html);
        Assert.DoesNotContain("SupplementRequest", html);
        Assert.DoesNotContain(">C1<", html);
        Assert.DoesNotContain("Closed", html);
    }

    [Fact]
    public async Task A14_supervisor_never_sees_kpi_or_review_entries()
    {
        var who = await app.NewUserAsync(AppRoles.Admin);
        var now = app.Clock.UtcNow;
        // BR-220 bỏ nhận xét đánh giá; dòng KPI và dòng kho lưu trữ là phần nhạy cảm còn lại
        await AddLogs(
            Log(who.Id, nameof(KpiTarget), "5", now, """{"Target":"10"}""", """{"Target":"12"}"""),
            Log(who.Id, nameof(ArchiveAccess), "3/Open", now, null, """{"Kind":"Open","Success":true}"""),
            Log(who.Id, nameof(Setting), "BackfillMaxDays", now));
        var f = new AuditFilter(Today, Today, who.Id);

        // Quyền xem nhật ký mặc định chỉ Trưởng phòng; Giám sát, Tổng hợp được cấp riêng thì vẫn bị lọc dòng nhạy cảm
        var sup = await app.NewUserAsync(AppRoles.Supervisor);
        var ana = await app.NewUserAsync(AppRoles.Analyst);
        await Grant(sup.Id, Perm.AuditView);
        await Grant(ana.Id, Perm.AuditView);

        var supRows = (await Query(sup.Id, AppRoles.Supervisor, f)).Items;
        Assert.Equal(["Cấu hình và quyền"], supRows.Select(r => r.GroupLabel));
        var anaRows = (await Query(ana.Id, AppRoles.Analyst, f)).Items;
        Assert.Equal(["Cấu hình và quyền", "Kho lưu trữ"], anaRows.Select(r => r.GroupLabel).Order());
        var adminRows = (await Query(await app.UserIdAsync("0912000001"), AppRoles.Admin, f)).Items;
        Assert.Equal(3, adminRows.Count);
        Assert.Contains(adminRows, r => r.What.StartsWith("Sửa mục tiêu KPI", StringComparison.Ordinal));

        // Chọn thẳng nhóm bị ẩn cũng không ra gì
        Assert.Equal(0, (await Query(sup.Id, AppRoles.Supervisor, f with { Group = AuditGroup.Kpi })).Total);
        // Qua trang: Giám sát được cấp quyền mở được, không thấy chữ KPI hay kho
        var c = await app.ClientAsync(sup.UserName!);
        var html = await c.GetStringAsync($"/admin/audit?nguoi={who.Id}");
        Assert.DoesNotContain("mục tiêu KPI", html);
        Assert.DoesNotContain("Mở gói", html);
        Assert.DoesNotContain("<option value=\"Kpi\"", html);

        // Bật kpi.view cho Giám sát thì thấy dòng KPI (BR-118)
        await Grant(sup.Id, Perm.KpiView);
        Assert.Equal(2, (await Query(sup.Id, AppRoles.Supervisor, f)).Total);
    }

    [Fact]
    public async Task A14_export_excel_escapes_formula_text()
    {
        var who = await app.NewUserAsync(AppRoles.Supervisor);
        await AddLogs(Log(who.Id, nameof(Setting), "CompanyName", app.Clock.UtcNow, """{"Value":"Công ty ABC"}""", """{"Value":"=HYPERLINK(\"http://x\")"}""", "+lý do"));
        var c = await app.ClientAsync("0912000001");
        var r = await c.GetAsync($"/admin/audit?handler=Export&nguoi={who.Id}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal(ExcelStyle.ContentType, r.Content.Headers.ContentType!.MediaType);
        using var book = new XLWorkbook(await r.Content.ReadAsStreamAsync());
        var sh = book.Worksheet(1);
        Assert.Equal("Lúc", sh.Cell(1, 1).GetString());
        // ClosedXML giữ dấu ' thành cờ QuotePrefix: Excel hiện nguyên chữ, không chạy công thức
        Assert.Equal("=HYPERLINK(\"http://x\")", sh.Cell(2, 7).GetString());
        Assert.True(sh.Cell(2, 7).Style.IncludeQuotePrefix);
        Assert.False(sh.Cell(2, 7).HasFormula);
        Assert.True(sh.Cell(2, 8).Style.IncludeQuotePrefix);
    }

    [Fact]
    public async Task A14_rep_denied()
    {
        var c = await app.ClientAsync("0912000004");
        var r = await c.GetAsync("/admin/audit");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("/account/access-denied", r.Headers.Location!.PathAndQuery);
        // Giám sát chưa được cấp quyền xem nhật ký cũng bị từ chối (BR-213 mặc định chỉ Trưởng phòng)
        var sup = await app.ClientAsync("0912000002");
        Assert.StartsWith("/account/access-denied", (await sup.GetAsync("/admin/audit")).Headers.Location!.PathAndQuery);
    }
}
