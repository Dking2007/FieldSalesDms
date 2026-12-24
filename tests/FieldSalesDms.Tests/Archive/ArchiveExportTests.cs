using System.Net;
using FieldSalesDms.Tests.M4;
using FieldSalesDms.Tests.M6;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Archive;
using ICSharpCode.SharpZipLib.Zip;
using Microsoft.EntityFrameworkCore;
using static FieldSalesDms.Tests.Archive.ArchiveKit;
using static FieldSalesDms.Tests.M7.M7Kit;

namespace FieldSalesDms.Tests.Archive;

/// <summary>Tải gói ra ngoài dạng ZIP mã hóa AES-256 (BR-167): chỉ gói đang mở, có quyền, có nhật ký; đọc lại bằng chính SharpZipLib.</summary>
[Collection(nameof(AppCollection))]
public class ArchiveExportTests(AppFixture app)
{
    private const string ZipPassword = "Mat khau tep ZIP 2055";

    private Task<(ArchiveSession? Session, string? Error)> OpenAsync(Guid user, int id) =>
        app.AsUser<ArchiveService, (ArchiveSession?, string?)>(user, (a, s) => a.OpenAsync(s, id, Password));

    private Task<(string? FileName, string? Error)> ExportAsync(Guid user, int id, string zipPassword, Stream output) =>
        app.AsUser<ArchiveService, (string?, string?)>(user, (a, s) => a.ExportAsync(s, id, zipPassword, output));

    private Task<int> DownloadsAsync(int id, bool success) =>
        app.Db(db => db.ArchiveAccesses.CountAsync(a => a.PackageId == id && a.Kind == ArchiveAccessKind.Download && a.Success == success));

    private static byte[] ReadEntry(ZipFile zip, ZipEntry e)
    {
        using var s = zip.GetInputStream(e);
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return ms.ToArray();
    }

    [Fact]
    public async Task BR167_export_zip_requires_password_and_opens_with_same_password()
    {
        var p = await app.SealedMonthAsync(1);
        var admin = await app.UserIdAsync(Admin);
        var (session, openError) = await OpenAsync(admin, p.Id);
        Assert.Null(openError);

        using var output = new MemoryStream();
        var (name, error) = await ExportAsync(admin, p.Id, ZipPassword, output);
        Assert.Null(error);
        Assert.Matches($"^LuuTru_{Year}-01_[A-Za-z0-9]+\\.zip$", name);

        // Đúng mật khẩu: mọi tệp mã hóa AES-256, nội dung khớp mã kiểm của gói
        output.Position = 0;
        using (var zip = new ZipFile(new MemoryStream(output.ToArray())) { Password = ZipPassword })
        {
            var entries = zip.Cast<ZipEntry>().Where(e => e.IsFile).ToList();
            Assert.Contains(entries, e => e.Name == "manifest.json");
            Assert.All(entries, e => Assert.True(e.IsCrypted && e.AESKeySize == 256, e.Name));
            foreach (var f in session!.Files)
            {
                var e = Assert.Single(entries, x => x.Name == f.Name);
                Assert.Equal(f.Sha256, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(ReadEntry(zip, e))));
            }
        }

        // Sai mật khẩu: không đọc được tệp nào
        using (var wrong = new ZipFile(new MemoryStream(output.ToArray())) { Password = "sai mật khẩu rồi" })
            Assert.ThrowsAny<ZipException>(() => ReadEntry(wrong, wrong.Cast<ZipEntry>().First(e => e.IsFile)));
        // Không có mật khẩu: cũng không đọc được
        using (var none = new ZipFile(new MemoryStream(output.ToArray())))
            Assert.ThrowsAny<ZipException>(() => ReadEntry(none, none.Cast<ZipEntry>().First(e => e.IsFile)));
    }

    [Fact]
    public async Task BR167_export_logged()
    {
        var p = await app.SealedMonthAsync(2);
        var analyst = await app.UserIdAsync(Analyst);
        await OpenAsync(analyst, p.Id);
        Assert.Null((await ExportAsync(analyst, p.Id, ZipPassword, new MemoryStream())).Error);
        Assert.Equal(1, await DownloadsAsync(p.Id, true));
        Assert.True(await app.Db(db => db.AuditLogs.AnyAsync(a => a.Entity == nameof(ArchiveAccess) && a.Key == $"{p.Id}/Download" && a.UserId == analyst)));
    }

    [Fact]
    public async Task BR167_export_requires_opened_package_and_long_zip_password()
    {
        var p = await app.SealedMonthAsync(3);
        var admin = await app.UserIdAsync(Admin);

        // Chưa mở gói bằng mật khẩu → không tải, không ghi gì ra
        var output = new MemoryStream();
        Assert.Equal(ArchiveService.ExportNeedsOpen, (await ExportAsync(admin, p.Id, ZipPassword, output)).Error);
        Assert.Equal(0, output.Length);

        await OpenAsync(admin, p.Id);
        Assert.Equal(ArchiveService.PasswordTooShort, (await ExportAsync(admin, p.Id, "123456789", output)).Error);
        Assert.Equal(0, output.Length);
        // Người khác chưa mở thì không dùng được khóa người này đang giữ
        Assert.Equal(ArchiveService.ExportNeedsOpen, (await ExportAsync(await app.UserIdAsync(Analyst), p.Id, ZipPassword, output)).Error);

        // Đóng gói → hết tải được
        await app.AsUser<ArchiveService, bool>(admin, (a, s) => { a.Close(s); return Task.FromResult(true); });
        Assert.Equal(ArchiveService.ExportNeedsOpen, (await ExportAsync(admin, p.Id, ZipPassword, output)).Error);
        Assert.Equal(0, await DownloadsAsync(p.Id, true));

        // Giám sát dù được cấp quyền mở kho lưu trữ vẫn không tải được
        var sup = await app.NewSupervisorAsync(app.BranchAId);
        await app.GrantAsync(sup.Id, Perm.ArchiveOpen);
        await Assert.ThrowsAsync<ForbiddenException>(() => ExportAsync(sup.Id, p.Id, ZipPassword, output));
    }

    [Fact]
    public async Task BR167_vault_page_downloads_encrypted_zip_of_opened_package()
    {
        var p = await app.SealedMonthAsync(4);
        var c = await app.ClientAsync(Admin);
        var before = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/luu-tru/kho"));
        Assert.DoesNotContain("Tải gói ZIP", before);

        var open = await TestHttp.PostFormAsync(c, "/admin/luu-tru/kho?handler=Open", new() { ["id"] = p.Id.ToString(), ["matKhau"] = Password }, "/admin/luu-tru/kho");
        var view = WebUtility.HtmlDecode(await c.GetStringAsync(open.Headers.Location!.ToString()));
        Assert.Contains("Tải gói ZIP có mật khẩu", view);
        Assert.Contains("handler=ExportZip", view);

        var mismatch = await TestHttp.PostFormAsync(c, "/admin/luu-tru/kho?handler=ExportZip",
            new() { ["id"] = p.Id.ToString(), ["matKhauZip"] = ZipPassword, ["nhapLai"] = ZipPassword + "x" }, "/admin/luu-tru/kho");
        Assert.Contains("Hai lần nhập mật khẩu không khớp.", WebUtility.HtmlDecode(await mismatch.Content.ReadAsStringAsync()));

        var temp = Directory.GetFiles(Path.GetTempPath(), "bsexport-*").ToHashSet();
        var r = await TestHttp.PostFormAsync(c, "/admin/luu-tru/kho?handler=ExportZip",
            new() { ["id"] = p.Id.ToString(), ["matKhauZip"] = ZipPassword, ["nhapLai"] = ZipPassword }, "/admin/luu-tru/kho");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Equal("application/zip", r.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", r.Headers.CacheControl?.ToString());
        Assert.Matches($"^LuuTru_{Year}-04_[A-Za-z0-9]+\\.zip$", r.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        var bytes = await r.Content.ReadAsByteArrayAsync();
        using (var zip = new ZipFile(new MemoryStream(bytes)) { Password = ZipPassword })
            Assert.NotEmpty(ReadEntry(zip, zip.GetEntry("manifest.json")));
        Assert.Equal(1, await DownloadsAsync(p.Id, true));

        // Tệp tạm (chỉ chứa bản đã mã hóa) bị xóa sau khi gửi xong
        for (var i = 0; i < 50 && Directory.GetFiles(Path.GetTempPath(), "bsexport-*").Any(f => !temp.Contains(f)); i++) await Task.Delay(100);
        Assert.DoesNotContain(Directory.GetFiles(Path.GetTempPath(), "bsexport-*"), f => !temp.Contains(f));
    }
}
