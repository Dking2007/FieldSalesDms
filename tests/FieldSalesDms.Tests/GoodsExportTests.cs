using System.Net;
using FieldSalesDms.Web.Data;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class GoodsExportTests(AppFixture app)
{
    [Fact]
    public async Task Export_flow_contains_header_and_rows_and_escapes_formula()
    {
        var branch = await app.NewBranchAsync();
        var rep = await app.NewRepAsync(branch);
        using (var scope = app.Factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.Where(u => u.Id == rep.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.FullName, "=HYPERLINK(1)"));
        var prodA = await app.NewProductAsync("Sản phẩm A");
        await app.ReceiveAsync(rep, (prodA.Id, 100));

        var c = await app.ClientAsync("0912000001");
        var r = await c.GetAsync($"/admin/hang-hoa?handler=Export&tab=luong-hang&ky=thang&phanHieu={branch}");
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7));
        Assert.Equal($"LuongHang_{today:yyyy-MM}.xlsx", r.Content.Headers.ContentDisposition!.FileNameStar ?? r.Content.Headers.ContentDisposition.FileName!.Trim('"'));

        using var book = new XLWorkbook(await r.Content.ReadAsStreamAsync());
        var sheet = book.Worksheets.First();
        Assert.Equal("Chuyên viên", sheet.Cell(1, 1).GetString());
        var name = sheet.Cell(2, 1);
        Assert.False(name.HasFormula);
        // Dấu ' của Excel: ô là chữ, hiện đúng tên, không chạy như công thức
        Assert.Equal("=HYPERLINK(1)", name.GetString());
        Assert.True(name.Style.IncludeQuotePrefix);
        Assert.Equal(XLDataType.Text, name.DataType);
        Assert.Equal("Sản phẩm A", sheet.Cell(2, 3).GetString());
        Assert.Equal(100, sheet.Cell(2, 5).GetValue<int>());

        var onHand = await c.GetAsync($"/admin/hang-hoa?handler=Export&tab=tren-tay&phanHieu={branch}");
        using var book2 = new XLWorkbook(await onHand.Content.ReadAsStreamAsync());
        var s2 = book2.Worksheets.First();
        Assert.Equal("Chuyên viên", s2.Cell(1, 1).GetString());
        Assert.Equal("Sản phẩm A", s2.Cell(1, 3).GetString());
        Assert.Equal(100, s2.Cell(2, 3).GetValue<int>());
    }

    [Fact]
    public void Excel_table_escapes_every_formula_prefix()
    {
        var bytes = FieldSalesDms.Web.Services.ExcelExportService.Table("Thử", ["A"], [["=1"], ["+1"], ["-1"], ["@x"], ["bình thường"], [5]]);
        using var book = new XLWorkbook(new MemoryStream(bytes));
        var s = book.Worksheet("Thử");
        Assert.Equal(["=1", "+1", "-1", "@x", "bình thường"], Enumerable.Range(2, 5).Select(r => s.Cell(r, 1).GetString()));
        Assert.All(Enumerable.Range(2, 4), r => Assert.True(s.Cell(r, 1).Style.IncludeQuotePrefix && !s.Cell(r, 1).HasFormula));
        Assert.False(s.Cell(6, 1).Style.IncludeQuotePrefix);
        Assert.Equal(5, s.Cell(7, 1).GetValue<int>());
    }
}
