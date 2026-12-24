using System.Net;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.Extensions.DependencyInjection;

namespace FieldSalesDms.Tests;

[Collection(nameof(AppCollection))]
public class CustomFieldTests(AppFixture app)
{
    private readonly string _u = TestData.Unique();

    private static CustomFieldDefinition Def(string label, CustomFieldType type, bool required = false, params string[] options) =>
        new() { Key = "k", Label = label, FieldType = type, IsRequired = required, Options = [.. options] };

    private static string? Error(CustomFieldDefinition d, string? value) =>
        CustomFieldService.Validate([d], new Dictionary<string, string?> { ["k"] = value }).GetValueOrDefault("CustomFields[k]");

    private async Task Run(Func<CustomFieldService, UserScope, Task> act)
    {
        await using var scope = app.ScopeAs(await app.UserIdAsync("0912000002"));
        await act(scope.ServiceProvider.GetRequiredService<CustomFieldService>(), await scope.ServiceProvider.GetRequiredService<ScopeService>().CurrentAsync());
    }

    [Fact]
    public void CustomField_answers_are_checked_by_type()
    {
        var channel = Def("Kênh bán chính", CustomFieldType.Select, true, "Khách lẻ", "Quán nước");
        Assert.Equal("Hãy chọn Kênh bán chính.", CustomFieldService.Validate([channel], null).Values.Single());
        Assert.NotNull(Error(channel, "Bán online"));
        Assert.Null(Error(channel, "Quán nước"));
        var boxes = Def("Số thùng lấy mỗi lần", CustomFieldType.Number);
        Assert.Equal("Số thùng lấy mỗi lần cần nhập số.", Error(boxes, "abc"));
        Assert.Null(Error(boxes, "1.200"));
        Assert.Null(Error(boxes, ""));
        Assert.NotNull(Error(Def("Ngày", CustomFieldType.Date), "16/12/2026"));
        Assert.NotNull(Error(Def("Có tủ", CustomFieldType.Bool), "yes"));
    }

    [Fact]
    public void CustomField_merge_keeps_answers_of_switched_off_questions()
    {
        var on = Def("A", CustomFieldType.Text);
        var json = CustomFieldService.Merge("{\"k\":\"cũ\",\"tat\":\"giữ\"}", [on], new Dictionary<string, string?> { ["k"] = " mới ", ["la"] = "lạ" });
        Assert.Equal(new Dictionary<string, string?> { ["k"] = "mới", ["tat"] = "giữ" }, CustomFieldService.Parse(json));
        Assert.Null(CustomFieldService.Merge("{\"k\":\"cũ\"}", [on], null));
    }

    [Fact]
    public Task CustomField_inactive_is_not_validated_or_listed() => Run(async (svc, s) =>
    {
        var id = (await svc.SaveAsync(s, new(null, CustomFieldEntity.Product, "Tắt " + _u, CustomFieldType.Text, null, false, 9, true))).Value;
        Assert.True((await svc.SaveAsync(s, new(id, CustomFieldEntity.Product, "Tắt " + _u, CustomFieldType.Text, null, true, 9, false))).Ok);
        Assert.DoesNotContain(await svc.ActiveAsync(CustomFieldEntity.Product), d => d.Id == id);
        Assert.Empty(CustomFieldService.Validate((await svc.ListAsync(CustomFieldEntity.Product)).Where(d => d.Id == id), null));
    });

    [Fact]
    public Task CustomField_rename_keeps_key_and_duplicate_gets_suffix() => Run(async (svc, s) =>
    {
        var id = (await svc.SaveAsync(s, new(null, CustomFieldEntity.Product, $"Giờ mở cửa {_u}", CustomFieldType.Text, null, false, 9, false))).Value;
        Assert.True((await svc.SaveAsync(s, new(id, CustomFieldEntity.Product, $"Giờ mở cửa buổi sáng {_u}", CustomFieldType.Text, null, false, 9, false))).Ok);
        var again = (await svc.SaveAsync(s, new(null, CustomFieldEntity.Product, $"Giờ mở cửa {_u}", CustomFieldType.Text, null, false, 9, false))).Value;
        var list = await svc.ListAsync(CustomFieldEntity.Product);
        Assert.Equal($"gio_mo_cua_{_u}", list.Single(d => d.Id == id).Key);
        Assert.Equal($"gio_mo_cua_{_u}_2", list.Single(d => d.Id == again).Key);
    });

    [Fact]
    public Task CustomField_select_needs_two_options() => Run(async (svc, s) =>
        Assert.True((await svc.SaveAsync(s, new(null, CustomFieldEntity.Product, "Chọn " + _u, CustomFieldType.Select, "Một\n\n", false, 9, true))).Errors.ContainsKey("Options")));

    [Fact]
    public async Task Supervisor_adds_question_through_form()
    {
        var c = await app.ClientAsync("0912000002");
        var label = "Có tủ trưng bày " + _u;
        var r = await TestHttp.PostFormAsync(c, "/admin/custom-fields?handler=Save&cho=diem-ban",
            new() { ["Input.Label"] = label, ["Input.FieldType"] = "4", ["Input.SortOrder"] = "1", ["Input.IsActive"] = "true" });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Contains(label, WebUtility.HtmlDecode(await c.GetStringAsync("/admin/custom-fields?cho=diem-ban")));
        Assert.DoesNotContain(label, WebUtility.HtmlDecode(await c.GetStringAsync("/admin/custom-fields?cho=san-pham")));
        Assert.Contains("Câu hỏi mới", WebUtility.HtmlDecode(await c.GetStringAsync("/admin/custom-fields?cho=san-pham&edit=0")));
    }
}
