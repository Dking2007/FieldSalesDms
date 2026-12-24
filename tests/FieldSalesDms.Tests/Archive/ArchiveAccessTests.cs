using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M6;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Jobs;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Archive;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.Archive.ArchiveKit;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.Archive;

/// <summary>Mở gói, đổi mật khẩu, khóa sau 5 lần sai, khôi phục, kiểm mã hằng đêm, giao diện kho (BR-164..167). Năm 2055, mỗi test một tháng riêng.</summary>
[Collection(nameof(AppCollection))]
public class ArchiveAccessTests(AppFixture app)
{
    private Task<(ArchiveSession? Session, string? Error)> OpenAsync(Guid user, int id, string password) =>
        app.AsUser<ArchiveService, (ArchiveSession?, string?)>(user, (a, s) => a.OpenAsync(s, id, password));

    private Task<int> AccessCountAsync(int id, ArchiveAccessKind kind, bool success) =>
        app.Db(db => db.ArchiveAccesses.CountAsync(a => a.PackageId == id && a.Kind == kind && a.Success == success));

    [Fact]
    public async Task BR165_open_with_correct_password_logs_access()
    {
        var p = await app.SealedMonthAsync(5);
        var admin = await app.UserIdAsync(Admin);
        var (session, error) = await OpenAsync(admin, p.Id, Password);
        Assert.Null(error);
        Assert.True(session!.AllOk);
        Assert.Contains(session.Files, f => f.Name.StartsWith("NhatKy_"));
        Assert.Equal(1, await AccessCountAsync(p.Id, ArchiveAccessKind.Open, true));
        Assert.True(await app.Db(db => db.AuditLogs.AnyAsync(a => a.Entity == nameof(ArchiveAccess) && a.Key == $"{p.Id}/Open" && a.UserId == admin)));

        // Khóa giữ trong bộ nhớ của chính người đã mở: xem lại được không cần mật khẩu; người khác thì không
        Assert.NotNull(await app.AsUser<ArchiveService, ArchiveSession?>(admin, (a, s) => a.GetSessionAsync(s, p.Id)));
        var name = session.Files.First().Name;
        Assert.NotNull(await app.AsUser<ArchiveService, byte[]?>(admin, (a, s) => a.ReadFileAsync(s, p.Id, name)));
        Assert.Null(await app.AsUser<ArchiveService, ArchiveSession?>(await app.UserIdAsync(Analyst), (a, s) => a.GetSessionAsync(s, p.Id)));
        // Giám sát dù được cấp quyền mở kho lưu trữ vẫn không mở được gói
        var sup = await app.NewSupervisorAsync(app.BranchAId);
        await app.GrantAsync(sup.Id, Perm.ArchiveOpen);
        await Assert.ThrowsAsync<ForbiddenException>(() => OpenAsync(sup.Id, p.Id, Password));
    }

    [Fact]
    public async Task BR165_five_wrong_passwords_lock_15_minutes()
    {
        var p = await app.SealedMonthAsync(6);
        var admin = await app.UserIdAsync(Admin);
        var t0 = DateTime.UtcNow;
        using (app.Clock.Freeze(t0))
        {
            for (var i = 1; i <= 4; i++)
                Assert.Equal($"Sai mật khẩu. Còn {5 - i} lần thử trước khi gói tạm khóa 15 phút.", (await OpenAsync(admin, p.Id, "sai mật khẩu " + i)).Error);
            Assert.StartsWith("Sai mật khẩu 5 lần. Gói tạm khóa đến", (await OpenAsync(admin, p.Id, "sai mật khẩu 5")).Error);
            var (s6, e6) = await OpenAsync(admin, p.Id, Password);
            Assert.Null(s6);
            Assert.Equal($"Gói đang tạm khóa đến {app.Clock.ToLocal(t0.AddMinutes(15)):HH:mm}.", e6);
        }
        Assert.Equal(5, await AccessCountAsync(p.Id, ArchiveAccessKind.FailedAttempt, false));
        using (app.Clock.Freeze(t0.AddMinutes(14)))
            Assert.StartsWith("Gói đang tạm khóa", (await OpenAsync(admin, p.Id, Password)).Error);
        using (app.Clock.Freeze(t0.AddMinutes(15).AddSeconds(1)))
            Assert.Null((await OpenAsync(admin, p.Id, Password)).Error);
        var row = await app.Db(db => db.ArchivePackages.AsNoTracking().SingleAsync(x => x.Id == p.Id));
        Assert.Equal((0, (DateTime?)null), (row.FailedAttempts, row.LockedUntil));
    }

    [Fact]
    public async Task BR165_old_password_fails_after_change()
    {
        var p = await app.SealedMonthAsync(7);
        var (analyst, admin) = (await app.UserIdAsync(Analyst), await app.UserIdAsync(Admin));
        var file = Path.Combine(app.ArchivePath, p.FilePath);
        var before = (await File.ReadAllBytesAsync(file), File.GetLastWriteTimeUtc(file));
        const string fresh = "mật khẩu mới của quý 3";

        Assert.StartsWith("Sai mật khẩu.", await app.AsUser<ArchiveService, string?>(analyst, (a, s) => a.ChangePasswordAsync(s, p.Id, "không đúng mật khẩu", fresh)));
        Assert.Equal("Mật khẩu phải có ít nhất 10 ký tự.", await app.AsUser<ArchiveService, string?>(analyst, (a, s) => a.ChangePasswordAsync(s, p.Id, Password, "ngắn")));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.AsUser<ArchiveService, string?>(admin, (a, s) => a.ChangePasswordAsync(s, p.Id, Password, fresh)));
        Assert.Null(await app.AsUser<ArchiveService, string?>(analyst, (a, s) => a.ChangePasswordAsync(s, p.Id, Password, fresh)));

        Assert.StartsWith("Sai mật khẩu.", (await OpenAsync(admin, p.Id, Password)).Error);
        Assert.Null((await OpenAsync(admin, p.Id, fresh)).Error);
        var row = await app.Db(db => db.ArchivePackages.AsNoTracking().SingleAsync(x => x.Id == p.Id));
        Assert.Equal(p.CipherSha256, row.CipherSha256);
        Assert.NotNull(row.PasswordChangedAt);
        Assert.NotEqual(p.Salt, row.Salt);
        Assert.Equal(before.Item1, await File.ReadAllBytesAsync(file));
        Assert.Equal(before.Item2, File.GetLastWriteTimeUtc(file));
        Assert.Equal(1, await AccessCountAsync(p.Id, ArchiveAccessKind.ChangePassword, true));
    }

    [Fact]
    public async Task BR166_recovery_key_opens_package_after_password_forgotten()
    {
        var key = await app.EnsureVaultAsync();
        var p = await app.SealedMonthAsync(8);
        var (admin, analyst) = (await app.UserIdAsync(Admin), await app.UserIdAsync(Analyst));
        const string fresh = "đặt lại sau khi quên 2055";
        // Đã bị khóa vì nhập sai nhiều lần: khóa khôi phục vẫn dùng được và bỏ khóa
        for (var i = 0; i < 5; i++) await OpenAsync(admin, p.Id, "quên mất rồi " + i);

        Assert.Equal("Khóa khôi phục không đúng.", await app.AsUser<ArchiveService, string?>(admin, (a, s) => a.RecoverAsync(s, p.Id, RecoveryKey.Generate(), fresh)));
        await Assert.ThrowsAsync<ForbiddenException>(() => app.AsUser<ArchiveService, string?>(analyst, (a, s) => a.RecoverAsync(s, p.Id, key, fresh)));
        Assert.Null(await app.AsUser<ArchiveService, string?>(admin, (a, s) => a.RecoverAsync(s, p.Id, RecoveryKey.Format(key), fresh)));

        Assert.Null((await OpenAsync(admin, p.Id, fresh)).Error);
        Assert.StartsWith("Sai mật khẩu.", (await OpenAsync(admin, p.Id, Password)).Error);
        Assert.Equal(1, await AccessCountAsync(p.Id, ArchiveAccessKind.Recover, true));
        Assert.Equal(1, await AccessCountAsync(p.Id, ArchiveAccessKind.Recover, false));
    }

    [Fact]
    public async Task BR164_integrity_job_detects_modified_file()
    {
        var p = await app.SealedMonthAsync(9);
        var ok = await app.SealedMonthAsync(9);
        await app.Svc<ArchiveService, int>(a => a.VerifyIntegrityAsync());
        Assert.True(await app.Db(db => db.ArchivePackages.Where(x => x.Id == p.Id).Select(x => x.IntegrityOk).SingleAsync()));

        var file = Path.Combine(app.ArchivePath, p.FilePath);
        var bytes = await File.ReadAllBytesAsync(file);
        bytes[bytes.Length / 2] ^= 0xFF;
        await File.WriteAllBytesAsync(file, bytes);

        await app.Svc<JobRunner, int>(async r => { await r.RunAsync(ArchiveIntegrityJob.JobName, DateOnly.FromDateTime(DateTime.UtcNow), default); return 0; });
        var rows = await app.Db(db => db.ArchivePackages.AsNoTracking().Where(x => x.Id == p.Id || x.Id == ok.Id).ToDictionaryAsync(x => x.Id));
        Assert.False(rows[p.Id].IntegrityOk);
        Assert.True(rows[ok.Id].IntegrityOk);
        Assert.NotNull(rows[p.Id].LastIntegrityCheckUtc);
        // Mở bằng đúng mật khẩu cũng báo tệp bị thay đổi
        Assert.Equal("Tệp gói đã bị thay đổi hoặc bị hỏng, không mở được.", (await OpenAsync(await app.UserIdAsync(Admin), p.Id, Password)).Error);

        var html = WebUtility.HtmlDecode(await (await app.ClientAsync(Admin)).GetStringAsync("/admin/luu-tru/kho"));
        Assert.Contains("Bị thay đổi", html);
        Assert.Contains("Nguyên vẹn", html);
    }

    [Fact]
    public async Task BR165_supervisor_and_rep_cannot_see_vault()
    {
        await app.SealedMonthAsync(10);
        var sup = await app.NewSupervisorAsync(app.BranchAId);
        await app.GrantAsync(sup.Id, Perm.ArchiveOpen);
        var c = await app.ClientAsync(sup.PhoneNumber!);
        var page = await c.GetAsync("/admin/luu-tru");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.DoesNotContain("Kho gói lưu trữ có khóa", await page.Content.ReadAsStringAsync());
        M6Kit.AssertDenied(await c.GetAsync("/admin/luu-tru/kho"));
        M6Kit.AssertDenied(await (await app.ClientAsync(Supervisor)).GetAsync("/admin/luu-tru/kho"));
        var rep = await (await app.ClientAsync("0912000004")).GetAsync("/admin/luu-tru/kho");
        Assert.NotEqual(HttpStatusCode.OK, rep.StatusCode);

        foreach (var phone in new[] { Admin, Analyst })
        {
            var cl = await app.ClientAsync(phone);
            Assert.Contains("Kho gói lưu trữ có khóa", WebUtility.HtmlDecode(await cl.GetStringAsync("/admin/luu-tru")));
            Assert.Contains("Kho gói lưu trữ có khóa", WebUtility.HtmlDecode(await cl.GetStringAsync("/admin/luu-tru/kho")));
        }
    }

    [Fact]
    public async Task BR167_download_offered_only_inside_opened_package()
    {
        var p = await app.SealedMonthAsync(11);
        var admin = await app.ClientAsync(Admin);
        var html = WebUtility.HtmlDecode(await admin.GetStringAsync("/admin/luu-tru/kho"));
        Assert.Contains($"LuuTru_{Year}-11_", html);
        Assert.DoesNotContain("Tải gói", html);
        Assert.DoesNotContain("handler=ExportZip", html);
        Assert.DoesNotContain("handler=Zip", html);
        // Kỳ đã niêm phong (gói đang hiệu lực) thì A29 không còn nút tải zip thường cho phạm vi đó
        Assert.DoesNotContain("handler=Zip", await admin.GetStringAsync($"/admin/luu-tru?ky={Year}-11&phanHieu={p.BranchId}"));
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/admin/luu-tru?handler=Zip&ky={Year}-11&phanHieu={p.BranchId}")).StatusCode);
        Assert.Contains("handler=Zip", await admin.GetStringAsync($"/admin/luu-tru?ky={Year}-11"));
    }

    [Fact]
    public async Task BR165_vault_page_open_flow_shows_files_and_logs()
    {
        var p = await app.SealedMonthAsync(12);
        var c = await app.ClientAsync(Admin);
        var bad = await TestHttp.PostFormAsync(c, "/admin/luu-tru/kho?handler=Open", new() { ["id"] = p.Id.ToString(), ["matKhau"] = "sai mật khẩu rồi" }, "/admin/luu-tru/kho");
        Assert.Contains("Sai mật khẩu. Còn 4 lần thử", WebUtility.HtmlDecode(await bad.Content.ReadAsStringAsync()));

        var ok = await TestHttp.PostFormAsync(c, "/admin/luu-tru/kho?handler=Open", new() { ["id"] = p.Id.ToString(), ["matKhau"] = Password }, "/admin/luu-tru/kho");
        Assert.Equal(HttpStatusCode.Redirect, ok.StatusCode);
        var view = await c.GetAsync(ok.Headers.Location!.ToString());
        Assert.Contains("no-store", view.Headers.CacheControl?.ToString());
        var html = WebUtility.HtmlDecode(await view.Content.ReadAsStringAsync());
        Assert.Contains("Lần mở này được ghi nhật ký", html);
        Assert.Contains($"NhatKy_{Year}-12.xlsx", html);
        Assert.Contains("Khớp mã kiểm", html);
        var sheet = WebUtility.HtmlDecode(await c.GetStringAsync($"/admin/luu-tru/kho?goi={p.Id}&tep={Uri.EscapeDataString($"NhatKy_{Year}-12.xlsx")}"));
        Assert.Contains("Người sửa", sheet);
        // Người khác (Tổng hợp) chưa nhập mật khẩu thì không xem được nội dung
        var other = WebUtility.HtmlDecode(await (await app.ClientAsync(Analyst)).GetStringAsync($"/admin/luu-tru/kho?goi={p.Id}"));
        Assert.DoesNotContain($"NhatKy_{Year}-12.xlsx", other);
    }
}
