using System.Net;
using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class ProductTests(AppFixture app)
{
    private const string Supervisor = "0912000002";
    public static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private readonly string _u = TestData.Unique();

    private ProductInput Input(decimal price = 25000, int? id = null) =>
        new(id, "SP" + _u, "Sản phẩm B " + _u, null, "Win\nSản phẩm B cũ", "bao", 10, price, null, false, null, null, null, null, 1, null);

    private async Task Run(Func<ProductService, UserScope, AppDbContext, Task> act, string phone = Supervisor)
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync(phone));
        var sp = scope.ServiceProvider;
        await act(sp.GetRequiredService<ProductService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync(), sp.GetRequiredService<AppDbContext>());
    }

    [Theory]
    [InlineData("2027-01-01", ProductStatus.Regular, ProductStatus.Draft)]
    [InlineData("2026-12-15", ProductStatus.Regular, ProductStatus.New)]
    [InlineData("2026-10-01", ProductStatus.Regular, ProductStatus.New)]
    [InlineData("2026-09-16", ProductStatus.Regular, ProductStatus.Regular)]
    [InlineData(null, ProductStatus.Regular, ProductStatus.Regular)]
    [InlineData("2026-12-01", ProductStatus.StopReceiving, ProductStatus.StopReceiving)]
    public void BR145_status_from_launch_date(string? launch, ProductStatus current, ProductStatus expected) =>
        Assert.Equal(expected, ProductService.StatusFor(launch is null ? null : DateOnly.Parse(launch), current, new(2026, 12, 15), 90));

    [Fact]
    public Task BR84_new_product_keeps_selling_points_and_image() => Run(async (svc, s, _) =>
    {
        var today = app.Clock.BusinessDate(app.Clock.UtcNow);
        var id = (await svc.SaveAsync(s, Input() with { LaunchDate = today, SellingPoints = "Vị nhẹ, vỏ mỏng" })).Value;
        Assert.Null(await svc.SetImageAsync(s, id, new MemoryStream(Png)));
        var p = (await svc.FindAsync(id))!;
        Assert.Equal((today, "Vị nhẹ, vỏ mỏng", ProductStatus.New), (p.LaunchDate, p.SellingPoints, p.Status));
        Assert.StartsWith("products/", p.ImagePath);
        Assert.Equal(["Win", "Sản phẩm B cũ"], p.Aliases);
        Assert.Equal(p.Name, p.ShortName);
        Assert.Equal(UploadService.NotAnImage, await svc.SetImageAsync(s, id, new MemoryStream("hello"u8.ToArray())));
    });

    [Fact]
    public Task BR62_price_must_be_whole_vnd() => Run(async (svc, s, _) =>
    {
        Assert.Equal("Giá là số nguyên đồng.", (await svc.SaveAsync(s, Input(25000.5m))).Errors["Price"]);
        Assert.Equal("Giá không được âm.", (await svc.SaveAsync(s, Input(-1))).Errors["Price"]);
    });

    [Fact]
    public Task BR61_price_change_logged_with_reason() => Run(async (svc, s, db) =>
    {
        var id = (await svc.SaveAsync(s, Input())).Value;
        Assert.Equal("Hãy ghi lý do đổi giá.", await svc.UpdatePriceAsync(s, id, 27000, " "));
        Assert.Equal("Hãy ghi lý do đổi giá.", (await svc.SaveAsync(s, Input(27000, id))).Errors["PriceReason"]);
        Assert.Null(await svc.UpdatePriceAsync(s, id, 27000, "Công ty tăng giá"));
        var log = await db.AuditLogs.SingleAsync(l => l.Entity == "Product" && l.Key == "Sản phẩm B " + _u && l.Action == AuditAction.Update);
        Assert.Equal(25000, JsonDocument.Parse(log.OldValues!).RootElement.GetProperty("Price").GetDecimal());
        Assert.Equal(27000, JsonDocument.Parse(log.NewValues!).RootElement.GetProperty("Price").GetDecimal());
        Assert.Equal("Công ty tăng giá", log.Reason);
    });

    [Fact]
    public Task Product_code_must_be_unique() => Run(async (svc, s, _) =>
    {
        Assert.True((await svc.SaveAsync(s, Input())).Ok);
        Assert.Equal("Mã sản phẩm này đã có.", (await svc.SaveAsync(s, Input() with { Code = "sp" + _u })).Errors["Code"]);
    });

    [Fact]
    public async Task BR54_analyst_cannot_change_price()
    {
        var id = 0;
        await Run(async (svc, s, _) => id = (await svc.SaveAsync(s, Input())).Value);
        await Run((svc, s, _) => Assert.ThrowsAsync<ForbiddenException>(() => svc.UpdatePriceAsync(s, id, 1, "x")), "0912000003");
        var html = WebUtility.HtmlDecode(await (await app.ClientAsync("0912000003")).GetStringAsync("/admin/catalog/products"));
        Assert.Contains("Sản phẩm B " + _u, html);
        Assert.DoesNotContain("Đổi giá</a>", html);
    }

    [Fact]
    public async Task CustomField_type_locked_once_product_has_answer()
    {
        var label = "Vị " + _u;
        await using var scope = app.ScopeAs(await app.UserIdAsync(Supervisor));
        var sp = scope.ServiceProvider;
        var (fields, s) = (sp.GetRequiredService<CustomFieldService>(), await sp.GetRequiredService<ScopeService>().CurrentAsync());
        var field = new CustomFieldInput(null, CustomFieldEntity.Product, label, CustomFieldType.Text, null, false, 1, true);
        var id = (await fields.SaveAsync(s, field)).Value;
        var key = (await fields.ListAsync(CustomFieldEntity.Product)).Single(d => d.Id == id).Key;
        Assert.True((await fields.SaveAsync(s, field with { Id = id, FieldType = CustomFieldType.Number })).Ok);
        Assert.Equal($"{label} cần nhập số.", (await sp.GetRequiredService<ProductService>().SaveAsync(s, Input() with { CustomFields = new() { [key] = "nhẹ" } })).Error);
        Assert.True((await sp.GetRequiredService<ProductService>().SaveAsync(s, Input() with { CustomFields = new() { [key] = "3" } })).Ok);
        Assert.Equal("Đã có dữ liệu, không đổi được cách trả lời. Hãy tạo câu hỏi mới.",
            (await fields.SaveAsync(s, field with { Id = id, FieldType = CustomFieldType.Date })).Errors["FieldType"]);
        Assert.True((await fields.FillPercentAsync(CustomFieldEntity.Product)).ContainsKey(key));
    }

    [Fact]
    public async Task Supervisor_creates_product_through_form_with_vietnamese_number()
    {
        var c = await app.ClientAsync(Supervisor);
        var today = app.Clock.BusinessDate(app.Clock.UtcNow);
        var form = new MultipartFormDataContent
        {
            { new StringContent("Sản phẩm B " + _u), "Input.Name" }, { new StringContent("W" + _u), "Input.Code" }, { new StringContent("12.000"), "Input.Price" },
            { new StringContent("10"), "Input.PackSize" }, { new StringContent(today.ToString("yyyy-MM-dd")), "Input.LaunchDate" }, { new StringContent("1"), "Input.SortOrder" },
            { new StringContent(await TestHttp.TokenAsync(c, "/admin/catalog/products/new")), "__RequestVerificationToken" },
            { new ByteArrayContent(Png), "image", "anh.png" },
        };
        var r = await c.PostAsync("/admin/catalog/products/new", form);
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        var html = WebUtility.HtmlDecode(await c.GetStringAsync("/admin/catalog/products"));
        var row = html[html.IndexOf("Sản phẩm B " + _u, StringComparison.Ordinal)..].Split("</tr>")[0];
        Assert.Contains("12.000", row);
        Assert.Contains(">Mới<", row);

        var id = 0;
        await Run(async (_, _, db) => id = await db.Products.Where(p => p.Code == "W" + _u).Select(p => p.Id).SingleAsync());
        Assert.Contains("value=\"12.000\"", await c.GetStringAsync($"/admin/catalog/products/{id}"));
        Assert.Contains("value=\"12.000\"", await c.GetStringAsync($"/admin/catalog/products?gia={id}"));
        Assert.Equal(HttpStatusCode.Redirect, (await TestHttp.PostFormAsync(c, "/admin/catalog/products?handler=Price", new() { ["id"] = id.ToString(), ["price"] = "13.500", ["reason"] = "Tăng" })).StatusCode);
        await Run(async (svc, _, _) => Assert.Equal(13500, (await svc.FindAsync(id))!.Price));
        Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/admin/catalog/products/999999")).StatusCode);
    }
}
