namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class ShellTests(AppFixture app)
{
    [Fact]
    public async Task Leaflet_is_not_loaded_in_field_area()
    {
        var c = await app.ClientAsync("0912000004");
        Assert.DoesNotContain("leaflet", await c.GetStringAsync("/field"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Settings_shows_tabs_for_catalog_users_fields_import()
    {
        var c = await app.ClientAsync("0912000002");
        var html = await c.GetStringAsync("/admin/settings");
        foreach (var (href, title) in new[]
        {
            ("/admin/catalog", "Danh mục"), ("/admin/users", "Người dùng"), ("/admin/custom-fields", "Thông tin thêm"),
            ("/admin/import", "Nạp dữ liệu"),
        })
            Assert.Contains($"<a href=\"{href}\">{title}</a>", html);
        Assert.Contains("<a href=\"/admin/settings\" aria-current=\"page\">Cấu hình</a>", html);
    }
}
