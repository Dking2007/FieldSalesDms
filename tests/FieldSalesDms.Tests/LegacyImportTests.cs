using System.Net;
using System.Net.Http.Headers;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Import;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class LegacyImportTests(AppFixture app)
{
    private const string Supervisor = "0912000002", SupervisorA = "0912000006";
    private static readonly object?[] Head = ["Tên khách hàng", "Điện thoại", "Phường/Xã", "Tỉnh/TP"];
    private readonly string _u = TestData.Unique();

    private async Task Run(Func<ImportService, UserScope, AppDbContext, IServiceProvider, Task> act, string phone = Supervisor)
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        var sp = scope.ServiceProvider;
        await act(sp.GetRequiredService<ImportService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync(), sp.GetRequiredService<AppDbContext>(), sp);
    }

    private static async Task<ImportBatch> Preview(ImportService svc, UserScope s, MemoryStream file, Dictionary<string, string>? options = null)
    {
        var r = await svc.PreviewAsync(s, ImportKind.LegacyOutlets, file, "so cu.xlsx", options);
        Assert.True(r.Ok, r.Error);
        return (await svc.FindAsync(s, r.Value))!;
    }

    private object?[] Row(string name, object? phone, string? commune = "Vũ Lễ") => [$"{name} {_u}", phone, commune, "Lạng Sơn"];

    [Fact]
    public Task BR152_phones_and_old_commune_names_are_fixed_in_preview() => Run(async (svc, s, db, _) =>
    {
        var before = await db.Outlets.CountAsync();
        var rows = (await Preview(svc, s, Xlsx.Of(Head, Row("Đầu cũ", "0122.888.0943"), Row("Máy bàn", "0203 3000 001"), Row("Tên cũ", null, "Vũ Sơn"), Row("Lạ", null, "Không Có"), Row("Trống", null, null)))).Rows;
        Assert.Equal((ImportRowStatus.AutoFixed, "0778880943"), (rows[0].Status, rows[0].Get("Phone")));
        Assert.Contains("Đổi đầu số cũ 0122 sang 077", rows[0].Messages);
        Assert.Equal((ImportRowStatus.Ok, "02033000001"), (rows[1].Status, rows[1].Get("Phone")));
        Assert.Equal((ImportRowStatus.AutoFixed, await db.Communes.Where(c => c.Name == "Vũ Lễ").Select(c => c.Id).SingleAsync()), (rows[2].Status, rows[2].Ids["CommuneId"]));
        Assert.Equal([ImportRowStatus.NeedsReview, ImportRowStatus.NeedsReview], rows[3..].Select(r => r.Status));
        Assert.Contains("Chưa có phường, xã", rows[4].Messages);
        Assert.Equal(before, await db.Outlets.CountAsync());
    });

    [Fact]
    public Task BR152_bad_rows_do_not_block_file_and_can_be_fixed_or_downloaded() => Run(async (svc, s, db, _) =>
    {
        var b = await Preview(svc, s, Xlsx.Of(Head, Row("Một", TestData.Phone()), Row("Hai", "09123"), ["", TestData.Phone(), "Vũ Lễ", "Lạng Sơn"], Row("Bốn", null)));
        Assert.Contains("Cần bổ sung tên", b.Rows[2].Messages);
        Assert.Null(await svc.EditRowAsync(s, b.Id, b.Rows[2].No, new Dictionary<string, string?> { ["Name"] = "Ba " + _u }));

        var r = await svc.CommitAsync(s, b.Id);
        Assert.Equal(3, r.Value);
        Assert.Equal("Lô này đã nhập rồi.", (await svc.CommitAsync(s, b.Id)).Error);
        Assert.Equal("Lô này đã nhập rồi.", await svc.EditRowAsync(s, b.Id, 2, new Dictionary<string, string?>()));
        Assert.Equal(3, await db.Outlets.CountAsync(o => o.SearchText.Contains(_u)));

        using var book = new XLWorkbook(new MemoryStream(ImportFiles.Errors(svc.For(b.Kind), b)));
        var sheet = book.Worksheets.First();
        Assert.Equal(2, sheet.LastRowUsed()!.RowNumber());
        Assert.Equal("Lý do", sheet.Row(1).LastCellUsed()!.GetText());
        Assert.Equal("Số điện thoại chưa đúng: 09123", sheet.Row(2).LastCellUsed()!.GetText());
    });

    [Fact]
    public async Task BR152_duplicate_phone_merges_without_overwriting()
    {
        var (phone, inFile) = (TestData.Phone(), TestData.Phone());
        var old = await app.NewOutletAsync("Tên đã có " + _u, phone: phone);
        await Run(async (svc, s, db, _) =>
        {
            var product = new Product { Code = "I" + _u, Name = "Nạp " + _u, ShortName = "Nạp " + _u };
            db.Products.Add(product);
            await db.SaveChangesAsync();
            var b = await Preview(svc, s, Xlsx.Of([.. Head, "Chủ", "Số lần ghé", product.Name],
                [$"Tên khác {_u}", $"{phone[..4]}.{phone[4..7]}.{phone[7..]}", "Vũ Lễ", "Lạng Sơn", "Bà Đào", 4, 120],
                [$"Gốc {_u}", inFile, "Vũ Lễ", "Lạng Sơn", null, 1, 10], [$"Lặp {_u}", inFile, "Vũ Lễ", "Lạng Sơn", "Ông Ba", 2, 20], [$"Riêng {_u}", inFile, "Vũ Lễ", "Lạng Sơn", null, 2, 0]),
                new() { ["month"] = "2026-11" });
            Assert.Equal((ImportRowStatus.PossibleDuplicate, old), (b.Rows[0].Status, b.Rows[0].Ids["OutletId"]));
            Assert.Contains("Trùng số với dòng 3", b.Rows[2].Messages);
            Assert.Null(await svc.SetActionAsync(s, b.Id, b.Rows[3].No, ImportRowAction.Create));
            Assert.Equal(4, (await svc.CommitAsync(s, b.Id)).Value);

            var all = await db.Outlets.AsNoTracking().Where(o => o.SearchText.Contains(_u)).OrderBy(o => o.Id).ToListAsync();
            Assert.Equal(["Tên đã có " + _u, "Gốc " + _u, "Riêng " + _u], all.Select(o => o.Name));
            Assert.Equal(["Bà Đào", "Ông Ba", null], all.Select(o => o.OwnerName));
            var sale = await db.LegacyMonthlySales.SingleAsync(x => x.OutletId == old);
            Assert.Equal((new DateOnly(2026, 11, 1), 120, 4), (sale.Month, sale.Quantity, sale.VisitCount));
            Assert.Equal(2, await db.LegacyMonthlySales.CountAsync(x => x.OutletId == all[1].Id));
        });
    }

    [Fact]
    public Task BR152_unknown_product_column_must_be_confirmed() => Run(async (svc, s, db, _) =>
    {
        var product = new Product { Code = "W" + _u, Name = "Win" + _u + "slim", ShortName = "Win" + _u + "slim" };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var header = "Win" + _u + "goderslim";
        var b = await Preview(svc, s, Xlsx.Of([.. Head, header, "Cột lạ"], [.. Row("Hỏi cột", null), "nhiều", 5]), new() { ["month"] = "2026-11" });
        Assert.Equal((product.Id, false), (b.Columns[0].ProductId, b.Columns[0].Confirmed));
        Assert.Equal("Xác nhận các cột sản phẩm trước.", (await svc.CommitAsync(s, b.Id)).Error);
        Assert.NotNull(await svc.ConfirmColumnsAsync(s, b.Id, new Dictionary<string, int?> { [header] = product.Id, ["Cột lạ"] = product.Id }));
        Assert.Null(await svc.ConfirmColumnsAsync(s, b.Id, new Dictionary<string, int?> { [header] = product.Id, ["Cột lạ"] = null }));
        b = (await svc.FindAsync(s, b.Id))!;
        Assert.Equal(ImportRowStatus.NeedsReview, b.Rows[0].Status); // "nhiều" không phải số bao
        Assert.Null(await svc.EditRowAsync(s, b.Id, b.Rows[0].No, new Dictionary<string, string?> { [header] = "15" }));
        Assert.Equal(1, (await svc.CommitAsync(s, b.Id)).Value);
        Assert.Equal(15, await db.LegacyMonthlySales.Where(x => x.ProductId == product.Id).Select(x => x.Quantity).SingleAsync());
    });

    [Fact]
    public Task BR152_imported_outlets_are_unverified_and_assigned() => Run(async (svc, s, db, _) =>
    {
        var rep = await app.UserIdAsync("0912000007");
        var b = await Preview(svc, s, Xlsx.Of(Head, Row("Giao người", null)), new() { ["rep"] = rep.ToString() });
        await svc.CommitAsync(s, b.Id);
        var o = await db.Outlets.SingleAsync(x => x.SearchText.Contains(_u));
        Assert.Equal((false, rep, LifecycleStage.Prospect, OutletType.Grocery), (o.IsVerified, o.AssignedRepId, o.LifecycleStage, o.Type));
    });

    [Fact]
    public async Task BR53_batch_is_private_and_BR51_supervisor_imports_for_any_branch()
    {
        var id = 0;
        await Run(async (svc, s, _, _) => id = (await Preview(svc, s, Xlsx.Of(Head, Row("Riêng tư", null)))).Id);
        await Run(async (svc, s, _, _) =>
        {
            Assert.Null(await svc.FindAsync(s, id));
            Assert.Equal("Không tìm thấy lô này.", (await svc.CommitAsync(s, id)).Error);
            var b = await Preview(svc, s, Xlsx.Of(Head, ["Xa " + _u, null, "Kim Sơn", "Ninh Bình"]));
            Assert.NotEqual(ImportRowStatus.Error, b.Rows[0].Status);
        }, SupervisorA);
        await Run((svc, s, _, _) => Assert.ThrowsAsync<ForbiddenException>(() => svc.PreviewAsync(s, ImportKind.LegacyOutlets, Xlsx.Of(Head), "x.xlsx")), "0912000003");
    }

    [Fact]
    public async Task Outlet_export_respects_scope_keeps_zero_and_imports_back_as_duplicates()
    {
        var (near, far) = (TestData.Phone(), TestData.Phone());
        await app.NewOutletAsync("=1+1 " + _u, phone: near, communeId: await app.NewCommuneAsync());
        await app.NewOutletAsync("Xa " + _u, "Kim Sơn", phone: far);
        await Run(async (svc, s, _, sp) =>
        {
            var bytes = await sp.GetRequiredService<ExcelExportService>().OutletsAsync(s.OnlyBranch(app.BranchAId), new(_u));
            using (var book = new XLWorkbook(new MemoryStream(bytes)))
            {
                var sheet = book.Worksheets.First();
                Assert.Equal(2, sheet.LastRowUsed()!.RowNumber());
                Assert.Equal((XLDataType.Text, PhoneNumber.Format(near)), (sheet.Cell(2, 4).DataType, sheet.Cell(2, 4).GetText()));
                Assert.Equal(("=1+1 " + _u, false), (sheet.Cell(2, 2).GetText(), sheet.Cell(2, 2).HasFormula));
            }
            Assert.Equal(ImportRowStatus.PossibleDuplicate, (await Preview(svc, s, new MemoryStream(bytes))).Rows.Single().Status);
        }, SupervisorA);
    }

    [Fact]
    public async Task Import_pages_upload_preview_and_commit()
    {
        var c = await app.ClientAsync(Supervisor);
        var template = await c.GetAsync("/admin/import/diem-ban?handler=Template");
        Assert.Equal(ExcelStyle.ContentType, template.Content.Headers.ContentType!.MediaType);

        var file = new ByteArrayContent(Xlsx.Of(Head, Row("Web một", "0122.000." + Random.Shared.Next(1000, 9999)), Row("Web hai", null)).ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue(ExcelStyle.ContentType);
        var r = await c.PostAsync("/admin/import/diem-ban", new MultipartFormDataContent { { new StringContent(await TestHttp.TokenAsync(c, "/admin/import/diem-ban")), "__RequestVerificationToken" }, { file, "file", "so.xlsx" } });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var url = r.Headers.Location!.OriginalString;
        var html = WebUtility.HtmlDecode(await c.GetStringAsync(url));
        Assert.Contains("Đã tự sửa 1", html);
        Assert.Contains("Nhập 2 dòng hợp lệ", html);
        Assert.DoesNotContain("AutoFixed<", html);
        Assert.Contains("Lưu dòng", WebUtility.HtmlDecode(await c.GetStringAsync(url + "?sua=2")));

        var edit = await TestHttp.PostFormAsync(c, url + "?handler=Row", new() { ["no"] = "3", ["keys"] = "Owner", ["cells"] = "Bà Tư", ["action"] = "Merge" });
        Assert.Equal(HttpStatusCode.Redirect, edit.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await TestHttp.PostFormAsync(c, url + "?handler=Commit", [])).StatusCode);
        Assert.Contains("Đã nhập 2 dòng", WebUtility.HtmlDecode(await c.GetStringAsync(url)));
        Assert.Contains("Bà Tư", WebUtility.HtmlDecode(await c.GetStringAsync("/admin/outlets?Q=" + _u)));
        var export = await c.GetAsync($"/admin/outlets?Q={_u}&handler=Export");
        Assert.Matches(@"DanhSachDiemBan_\d{4}-\d{2}-\d{2}\.xlsx", export.Content.Headers.ContentDisposition!.FileName!);
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/admin/import/khong-co")).StatusCode);
    }
}
