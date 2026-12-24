using System.Net;
using System.Text.RegularExpressions;
using static FieldSalesDms.Tests.M6.KpiScenario;

namespace FieldSalesDms.Tests.M6;

/// <summary>
/// Chữ trên các màn M6 (glossary.md): không có chữ "chỉ tiêu" (không giao chỉ tiêu), không hiện mã nội bộ (K01..K12, BR-xx, A1, A9, A23..A26)
/// hay tên enum; gồm Diễn biến và Báo cáo theo ngày. Chỉ xét chữ người dùng đọc được: bỏ thẻ script, style, mọi thẻ và thuộc tính.
/// </summary>
[Collection(nameof(AppCollection))]
public class UiTextTests(AppFixture app)
{
    private static readonly Regex[] Forbidden =
    [
        new(@"chỉ tiêu", RegexOptions.IgnoreCase),
        new(@"nhận phiên", RegexOptions.IgnoreCase),
        new(@"\bK(0[1-9]|1[0-2])\b"),
        new(@"\bBR-\d+"),
        new(@"\bA(1|9|2[3-6]|3[89]|4[23])\b"),
        new(@"\b(Fresh|Stale|Silent|NotStarted|SameMonthLastYear|Last3MonthAverage|VisitSold|VisitNotSold|AnnouncementAck|ThisWeek|LastWeek|MonthToDate|Received|Spread)\b"),
        new(@"\b(Preparing|Closing|Closed|SessionStatus|Manual|NewProductCoveragePct|ReceivedQty|OpenSupplementRequests|ReviewJson|IsProvisional)\b"),
    ];

    public static string VisibleText(string html)
    {
        var t = Regex.Replace(html, @"<(script|style)\b.*?</\1>", " ", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        t = Regex.Replace(t, @"<[^>]+>", " ");
        return WebUtility.HtmlDecode(t);
    }

    private static void AssertClean(string url, string html)
    {
        var text = VisibleText(html);
        foreach (var re in Forbidden)
        {
            var m = re.Match(text);
            Assert.False(m.Success, $"{url}: có chữ cấm \"{m.Value}\" … {(m.Success ? text.Substring(Math.Max(0, m.Index - 40), Math.Min(80, text.Length - Math.Max(0, m.Index - 40))) : "")}");
        }
    }

    [Fact]
    public async Task No_internal_codes_or_quota_word_on_m6_pages()
    {
        var k = await TravelKit.CreateAsync(app);
        await app.ScoreAsync(k.Rep.Id, 2026, 11, 82.5m, 20, false, "B", ("K01", 90m), ("K04", 70m));
        var area = await Db(app, db => Task.FromResult(db.SalesAreaCommunes.Where(c => c.CommuneId == k.CommuneId).Select(c => c.SalesAreaId).First()));
        using var _ = app.Clock.Freeze(Vn(TravelKit.Day, 15));
        var admin = await app.ClientAsync(M6Kit.Admin);
        string[] urls =
        [
            "/admin", "/admin?to=nguy-co", "/admin/tong-quan", "/admin/tong-quan?ky=nam",
            $"/admin/dieu-hanh/phan-hieu/{k.BranchId}", $"/admin/dieu-hanh/khu-vuc/{area}", $"/admin/dieu-hanh/chuyen-vien/{k.Rep.Id}", $"/admin/dieu-hanh/diem-ban/{k.Outlets[0]}",
            "/admin/doi-ngu", "/admin/doi-ngu/kpi?thang=2026-11", "/admin/doi-ngu/kpi?tab=nam&thang=2026-11", "/admin/settings/kpi",
            $"/admin/doi-ngu/{k.Rep.Id}?thang=2026-11", $"/admin/doi-ngu/{k.Rep.Id}/hanh-trinh?thang=2026-11&ngay=2026-11-10", $"/admin/doi-ngu/{k.Rep.Id}/dia-diem?thang=2026-11",
            $"/admin/doi-ngu/{k.Rep.Id}/hang-hoa?thang=2026-11", $"/admin/doi-ngu/{k.Rep.Id}/ho-so",
            "/admin/bao-cao", "/admin/bao-cao/theo-phan-hieu", "/admin/bao-cao/theo-san-pham", "/admin/bao-cao/theo-ky", "/admin/bao-cao/nhap-tai-cho", "/admin/bao-cao/thuc-hien-ke-hoach",
            "/admin/truc-tiep", "/admin/truc-tiep?handler=Events&after=0", "/admin/truc-tiep/trinh-chieu", $"/admin/truc-tiep?handler=Feed&ph={k.BranchId}",
            "/admin/dien-bien", "/admin/dien-bien?n=52", $"/admin/dien-bien?k=b{k.BranchId}", $"/admin/dien-bien?k={Web.Services.TrendService.RepKey(k.Rep.Id)}&sp={k.ProductId}",
            $"/admin/so-lieu-ngay?ph={k.BranchId}", "/admin/bao-cao/phan-tich?ky=nam", "/admin/tim?q=diem", "/admin/san-pham",
            "/admin/so-lieu-ngay/bao-cao", $"/admin/so-lieu-ngay/bao-cao?khoang=dau-thang&ph={k.BranchId}&so=doanh-thu", "/admin/so-lieu-ngay/bao-cao?khoang=tuan-truoc&so=diem-rai",
        ];
        foreach (var url in urls)
        {
            var r = await admin.GetAsync(url);
            Assert.True(r.StatusCode == HttpStatusCode.OK, $"{url}: {(int)r.StatusCode}");
            AssertClean(url, await r.Content.ReadAsStringAsync());
        }
        var sup = await app.NewSupervisorAsync(k.BranchId);
        AssertClean("/admin (Giám sát)", await (await app.ClientAsync(sup.PhoneNumber!)).GetStringAsync("/admin"));
        AssertClean("/admin/dien-bien (Giám sát)", await (await app.ClientAsync(sup.PhoneNumber!)).GetStringAsync("/admin/dien-bien"));
        AssertClean("/admin/so-lieu-ngay/bao-cao (Tổng hợp)", await (await app.ClientAsync(M6Kit.Analyst)).GetStringAsync("/admin/so-lieu-ngay/bao-cao"));
        AssertClean("/field/toi/ket-qua", await (await app.ClientAsync(k.Rep.PhoneNumber!)).GetStringAsync("/field/toi/ket-qua"));
    }

    /// <summary>Màn Phiên tháng, trình chuẩn bị 4 bước, thanh phiên và thẻ Đầu tháng (M6b): không "chỉ tiêu", không "nhận phiên", không tên trạng thái tiếng Anh.</summary>
    [Fact]
    public async Task No_internal_codes_or_quota_word_on_m6b_pages()
    {
        const int y = 2053; // năm riêng: 2051 của SessionPageTests, 2052 của MonthStartTests
        var rep = await app.NewRepAsync();
        await M7.M7Kit.InsertReceiptAsync(app, rep, new DateOnly(y, 11, 20), (await app.NewProductAsync()).Id, qty: 30);
        using var _ = app.Clock.Freeze(M6b.M6bKit.Vn(y, 12, 3));
        var admin = await app.ClientAsync(M6Kit.Admin);
        var r0 = await admin.PostAsync("/admin/phien-thang?handler=Prepare", new FormUrlEncodedContent(new Dictionary<string, string> { ["__RequestVerificationToken"] = await TestHttp.TokenAsync(admin, "/admin/phien-thang") }));
        Assert.Equal(HttpStatusCode.Redirect, r0.StatusCode);
        var week = System.Globalization.ISOWeek.GetWeekOfYear(new DateTime(y, 12, 4));
        string[] urls =
        [
            "/admin/phien-thang", $"/admin/phien-thang/{y}", $"/admin/phien-thang/{y}/q4", $"/admin/phien-thang/{y}/11", $"/admin/phien-thang/{y}/12/tuan/{week}",
            $"/admin/phien-thang/{y}/12?handler=Receipts&after=0",
            $"/admin/phien-thang/{y + 1}/1/chuan-bi?buoc=1", $"/admin/phien-thang/{y + 1}/1/chuan-bi?buoc=2", $"/admin/phien-thang/{y + 1}/1/chuan-bi?buoc=3", $"/admin/phien-thang/{y + 1}/1/chuan-bi?buoc=4",
        ];
        foreach (var url in urls)
        {
            var r = await admin.GetAsync(url);
            Assert.True(r.StatusCode == HttpStatusCode.OK, $"{url}: {(int)r.StatusCode}");
            AssertClean(url, await r.Content.ReadAsStringAsync());
        }
        var c = await app.ClientAsync(rep.UserName!);
        AssertClean("/field/dau-thang", await c.GetStringAsync("/field/dau-thang"));
    }
}
