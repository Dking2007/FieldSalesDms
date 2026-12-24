using System.Net;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Import;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class DistributorEntryTests(AppFixture app)
{
    private const string Supervisor = "0912000002", SupervisorA = "0912000006";
    private static readonly DateTime Now = new(2026, 12, 15, 3, 0, 0, DateTimeKind.Utc);
    private readonly string _u = TestData.Unique();

    private async Task Run(Func<DistributorEntryService, UserScope, AppDbContext, IServiceProvider, Task> act, string phone = Supervisor)
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        using var frozen = app.Clock.Freeze(Now);
        var sp = scope.ServiceProvider;
        await act(sp.GetRequiredService<DistributorEntryService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync(), sp.GetRequiredService<AppDbContext>(), sp);
    }

    private static DateOnly Dec(int day) => new(2026, 12, day);
    private static Dictionary<int, int> Q(Product p, int n) => new() { [p.Id] = n };

    [Fact]
    public async Task BR188_shipment_requires_active_distributor_and_positive_lines()
    {
        var p = await app.NewProductAsync();
        var (waiting, active) = (await app.NewDistributorAsync(status: DistributorStatus.Registering), await app.NewDistributorAsync());
        await Run(async (svc, s, _, _) =>
        {
            Assert.Equal("Chỉ nhà phân phối đang hoạt động mới được ghi số.", (await svc.SaveShipmentAsync(s, new(null, waiting, Dec(14), "PX-1", Q(p, 10)))).Error);
            Assert.Equal("Số bao phải lớn hơn 0.", (await svc.SaveShipmentAsync(s, new(null, active, Dec(14), "PX-1", Q(p, 0)))).Error);
            Assert.Equal("Hãy nhập ít nhất một sản phẩm.", (await svc.SaveShipmentAsync(s, new(null, active, Dec(14), "PX-1", new Dictionary<int, int>()))).Error);
            Assert.True((await svc.SaveShipmentAsync(s, new(null, active, Dec(14), "PX-1", Q(p, 10)))).Ok);
        });
    }

    [Fact]
    public async Task BR188_duplicate_company_doc_no_and_future_date_rejected()
    {
        var p = await app.NewProductAsync();
        var (d, other) = (await app.NewDistributorAsync(), await app.NewDistributorAsync());
        await Run(async (svc, s, _, _) =>
        {
            Assert.True((await svc.SaveShipmentAsync(s, new(null, d, Dec(14), "PX-2026-1184", Q(p, 10)))).Ok);
            Assert.Equal("Số phiếu PX-2026-1184 đã ghi ngày 14/12/2026.", (await svc.SaveShipmentAsync(s, new(null, d, Dec(15), " PX-2026-1184 ", Q(p, 10)))).Errors["CompanyDocNo"]);
            Assert.True((await svc.SaveShipmentAsync(s, new(null, other, Dec(15), "PX-2026-1184", Q(p, 10)))).Ok);
            Assert.Equal("Ngày xuất không được sau hôm nay.", (await svc.SaveShipmentAsync(s, new(null, d, Dec(16), "PX-2", Q(p, 10)))).Errors["ShippedOn"]);
        });
    }

    [Fact]
    public async Task BR188_edit_logs_old_and_new_quantity_and_delete_is_soft_with_reason()
    {
        var (p, p2) = (await app.NewProductAsync(), await app.NewProductAsync());
        var d = await app.NewDistributorAsync();
        await Run(async (svc, s, db, _) =>
        {
            var no = "PX-" + _u;
            var id = (await svc.SaveShipmentAsync(s, new(null, d, Dec(14), no, new Dictionary<int, int> { [p.Id] = 3000, [p2.Id] = 5 }))).Value;
            var edit = new ShipmentInput(id, d, Dec(14), no, Q(p, 300));
            Assert.Equal("Hãy ghi lý do sửa.", (await svc.SaveShipmentAsync(s, edit)).Errors["Reason"]);
            Assert.True((await svc.SaveShipmentAsync(s, edit with { Reason = "Gõ thừa số 0" })).Ok);
            Assert.Equal(300, await db.DistributorShipmentLines().Where(l => l.DistributorShipmentId == id).SumAsync(l => l.Quantity));
            var log = await db.AuditLogs.SingleAsync(a => a.Entity == nameof(DistributorShipmentLine) && a.Key == $"{no}, {p.Name}" && a.Reason == "Gõ thừa số 0");
            Assert.Contains("3000", log.OldValues);
            Assert.Contains("300", log.NewValues);

            Assert.Equal("Hãy ghi lý do xóa.", await svc.DeleteShipmentAsync(s, id, ""));
            Assert.Null(await svc.DeleteShipmentAsync(s, id, "Nhập trùng"));
            var x = await db.DistributorShipments.AsNoTracking().SingleAsync(e => e.Id == id);
            Assert.Equal((true, s.UserId), (x.IsDeleted, x.DeletedById));
            Assert.True(await db.AuditLogs.AnyAsync(a => a.Key == no && a.Reason == "Nhập trùng"));
            Assert.True((await svc.SaveShipmentAsync(s, new(null, d, Dec(14), no, Q(p, 10)))).Ok);
        });
    }

    [Fact]
    public async Task BR188_excel_import_creates_many_shipments()
    {
        var p = await app.NewProductAsync();
        var d = await app.NewDistributorAsync(name: "Đại lý Hoàng Long " + _u);
        await Run(async (svc, s, db, sp) =>
        {
            var import = sp.GetRequiredService<ImportService>();
            var file = Xlsx.Of(["Ngày xuất", "Số phiếu", "Nhà phân phối", p.Name],
                ["12/12/2026", "A1", "dai ly hoang long " + _u, 100], ["13/12/2026", "A2", "Đại lý Hoàng Long " + _u, 200], [new DateTime(2026, 12, 14), "A3", "Đại lý Hoàng Long " + _u, 1500], ["14/12/2026", "A4", "Không có " + _u, 5]);
            var r = await import.PreviewAsync(s, ImportKind.DistributorShipments, file, "phieu.xlsx");
            var b = (await import.FindAsync(s, r.Value))!;
            Assert.Equal([ImportRowStatus.Ok, ImportRowStatus.Ok, ImportRowStatus.Ok, ImportRowStatus.Error], b.Rows.Select(x => x.Status));
            Assert.Contains("Không tìm thấy nhà phân phối Không có " + _u, b.Rows[3].Messages);
            Assert.Equal(3, (await import.CommitAsync(s, b.Id)).Value);
            Assert.Equal([100, 200, 1500], await svc.Shipments(s).Where(x => x.DistributorId == d).OrderBy(x => x.ShippedOn).Select(x => x.Lines.Single().Quantity).ToListAsync());

            file.Position = 0; // nạp lại đúng file đó thì không dòng nào vào
            var again = (await import.FindAsync(s, (await import.PreviewAsync(s, ImportKind.DistributorShipments, file, "phieu.xlsx")).Value))!;
            Assert.All(again.Rows, x => Assert.Equal(ImportRowStatus.Error, x.Status));
        });
    }

    [Fact]
    public async Task BR189_report_period_must_be_valid_and_not_overlap()
    {
        var p = await app.NewProductAsync();
        var d = await app.NewDistributorAsync();
        await Run(async (svc, s, _, _) =>
        {
            Task<ServiceResult<int>> Save(DateOnly from, DateOnly to, DateOnly received, int n = 10) => svc.SaveReportAsync(s, new(null, d, from, to, received, Q(p, n)));
            Assert.Equal("Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.", (await Save(Dec(12), Dec(1), Dec(13))).Errors["FromDate"]);
            Assert.Equal("Ngày nhận báo cáo phải sau ngày cuối kỳ.", (await Save(Dec(1), Dec(12), Dec(10))).Errors["ReceivedOn"]);
            Assert.True((await Save(Dec(1), Dec(10), Dec(10))).Ok);
            Assert.Equal("Kỳ này trùng với báo cáo 01/12/2026 – 10/12/2026 đã ghi.", (await Save(Dec(10), Dec(12), Dec(13))).Errors["FromDate"]);
            Assert.True((await Save(Dec(11), Dec(12), Dec(13), 0)).Ok);
        });
    }

    [Fact]
    public async Task BR51_supervisor_sees_entries_of_other_branch()
    {
        var p = await app.NewProductAsync();
        var far = await app.NewDistributorAsync(app.BranchBId);
        var id = 0;
        await Run(async (svc, s, _, _) => id = (await svc.SaveShipmentAsync(s, new(null, far, Dec(14), "XA", Q(p, 10)))).Value);
        await Run(async (svc, s, _, _) =>
        {
            Assert.True(await svc.Shipments(s).AnyAsync(x => x.Id == id));
            Assert.True((await svc.SaveShipmentAsync(s, new(null, far, Dec(14), "XA2", Q(p, 10)))).Ok);
        }, SupervisorA);
    }

    [Fact]
    public async Task BR188_entries_page_saves_lists_and_shows_errors()
    {
        var (p, p2) = (await app.NewProductAsync(), await app.NewProductAsync());
        var name = "Đại lý " + _u;
        var d = await app.NewDistributorAsync(name: name);
        var c = await app.ClientAsync(Supervisor);
        var url = $"/admin/distributors/entries?npp={d}";
        Dictionary<string, string> form = new() { ["Input.DistributorId"] = $"{d}", ["Input.A"] = "2026-12-01", ["Input.No"] = "PX-" + _u, [$"Input.Quantities[{p.Id}]"] = "1.000", [$"Input.Quantities[{p2.Id}]"] = "500" };
        await TestHttp.PostFormAsync(c, url, form);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync(url));
        Assert.Contains($"Công ty xuất 1.500 bao, {name}", html);
        Assert.Contains($"PX-{_u}: ", html);

        form = new() { ["Input.DistributorId"] = $"{d}", ["Input.A"] = "2026-11-01", ["Input.B"] = "2026-11-30", ["Input.C"] = "2026-12-02", [$"Input.Quantities[{p.Id}]"] = "700" };
        await TestHttp.PostFormAsync(c, url + "&ban-ra=true", form);
        var again = await TestHttp.PostFormAsync(c, url + "&ban-ra=true", form);
        Assert.Contains("Kỳ này trùng với báo cáo 01/11/2026 – 30/11/2026 đã ghi.", WebUtility.HtmlDecode(await again.Content.ReadAsStringAsync()));
    }
}

internal static class EntryDb
{
    public static IQueryable<DistributorShipmentLine> DistributorShipmentLines(this AppDbContext db) => db.Set<DistributorShipmentLine>().AsNoTracking();
}
