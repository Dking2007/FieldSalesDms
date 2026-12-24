using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Options: mỗi dòng một lựa chọn.</summary>
public record CustomFieldInput(int? Id, CustomFieldEntity EntityType, string? Label, CustomFieldType FieldType, string? Options, bool IsRequired, int SortOrder, bool IsActive);

/// <summary>Model của _CustomFields.cshtml: các câu đang hỏi và câu trả lời đang có.</summary>
public record CustomFieldForm(IReadOnlyList<CustomFieldDefinition> Defs, IReadOnlyDictionary<string, string?> Values);

/// <summary>Câu hỏi thêm trên điểm bán và sản phẩm: khai báo, kiểm câu trả lời, đọc ghi jsonb.</summary>
public partial class CustomFieldService(AppDbContext db)
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public Task<List<CustomFieldDefinition>> ActiveAsync(CustomFieldEntity e) =>
        db.CustomFieldDefinitions.AsNoTracking().Where(d => d.EntityType == e && d.IsActive).OrderBy(d => d.SortOrder).ThenBy(d => d.Label).ToListAsync();

    public Task<List<CustomFieldDefinition>> ListAsync(CustomFieldEntity e) =>
        db.CustomFieldDefinitions.AsNoTracking().Where(d => d.EntityType == e).OrderByDescending(d => d.IsActive).ThenBy(d => d.SortOrder).ThenBy(d => d.Label).ToListAsync();

    public async Task<ServiceResult<int>> SaveAsync(UserScope s, CustomFieldInput input)
    {
        s.EnsureCanEditCatalog();
        var label = input.Label?.Trim() ?? "";
        var options = (input.Options ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
        if (label.Length is 0 or > 100) return ServiceResult<int>.Fail("Label", "Nhập câu hỏi, tối đa 100 ký tự.");
        if (input.FieldType == CustomFieldType.Select && options.Count < 2) return ServiceResult<int>.Fail("Options", "Ghi ít nhất 2 lựa chọn, mỗi dòng một lựa chọn.");
        if (input.FieldType != CustomFieldType.Select) options = [];

        var d = input.Id is { } id ? await db.CustomFieldDefinitions.FindAsync(id) : new CustomFieldDefinition { EntityType = input.EntityType };
        if (d is null) return ServiceResult<int>.Fail("Không tìm thấy câu hỏi này.");
        if (await db.CustomFieldDefinitions.AnyAsync(x => x.Id != d.Id && x.EntityType == d.EntityType && x.Label.ToLower() == label.ToLower()))
            return ServiceResult<int>.Fail("Label", "Đã có câu hỏi này.");

        if (d.Id != 0 && d.FieldType != input.FieldType && await HasAnswersAsync(d))
            return ServiceResult<int>.Fail("FieldType", "Đã có dữ liệu, không đổi được cách trả lời. Hãy tạo câu hỏi mới.");

        if (d.Id == 0)
        {
            d.Key = await NewKeyAsync(d.EntityType, label);
            db.CustomFieldDefinitions.Add(d);
        }
        (d.Label, d.FieldType, d.Options, d.IsRequired, d.SortOrder, d.IsActive) = (label, input.FieldType, options, input.IsRequired, input.SortOrder, input.IsActive);
        await db.SaveChangesAsync();
        return ServiceResult<int>.Success(d.Id);
    }

    /// <summary>Đã có ai trả lời câu này chưa.</summary>
    private Task<bool> HasAnswersAsync(CustomFieldDefinition d) => d.EntityType == CustomFieldEntity.Product
        ? db.Products.AnyAsync(p => EF.Functions.JsonExists(p.CustomFields!, d.Key))
        : db.Outlets.AnyAsync(o => EF.Functions.JsonExists(o.CustomFields!, d.Key));

    /// <summary>Phần trăm bản ghi đã trả lời, theo khóa câu hỏi.</summary>
    public async Task<IReadOnlyDictionary<string, int>> FillPercentAsync(CustomFieldEntity e)
    {
        var rows = e == CustomFieldEntity.Product ? db.Products.Select(p => p.CustomFields) : db.Outlets.Select(o => o.CustomFields);
        var total = await rows.CountAsync();
        var answered = await rows.Where(j => j != null).ToListAsync();
        return answered.SelectMany(j => Parse(j).Keys).GroupBy(k => k).ToDictionary(g => g.Key, g => (int)Math.Round(100.0 * g.Count() / total));
    }

    private async Task<string> NewKeyAsync(CustomFieldEntity e, string label)
    {
        var slug = NotWord().Replace(TextSearch.Fold(label), "_").Trim('_');
        if (slug == "") slug = "cau_hoi";
        var used = await db.CustomFieldDefinitions.Where(x => x.EntityType == e && x.Key.StartsWith(slug)).Select(x => x.Key).ToListAsync();
        return Enumerable.Range(1, int.MaxValue).Select(n => n == 1 ? slug : $"{slug}_{n}").First(k => !used.Contains(k));
    }

    /// <summary>Lỗi theo tên ô "CustomFields[khóa]". Câu hỏi đã tắt thì bỏ qua.</summary>
    public static Dictionary<string, string> Validate(IEnumerable<CustomFieldDefinition> defs, IReadOnlyDictionary<string, string?>? values)
    {
        var errors = new Dictionary<string, string>();
        foreach (var d in defs.Where(d => d.IsActive))
        {
            var v = values?.GetValueOrDefault(d.Key)?.Trim();
            var error = string.IsNullOrEmpty(v)
                ? d.IsRequired ? $"Hãy {(d.FieldType is CustomFieldType.Select or CustomFieldType.Bool or CustomFieldType.Date ? "chọn" : "nhập")} {d.Label}." : null
                : d.FieldType switch
                {
                    CustomFieldType.Number when !decimal.TryParse(v, NumberStyles.Number, Vi, out _) => $"{d.Label} cần nhập số.",
                    CustomFieldType.Date when !DateOnly.TryParseExact(v, "yyyy-MM-dd", out _) => $"{d.Label} cần chọn ngày.",
                    CustomFieldType.Select when !d.Options.Contains(v) => $"{d.Label}: chọn một trong các lựa chọn có sẵn.",
                    CustomFieldType.Bool when v is not ("true" or "false") => $"{d.Label}: chọn Có hoặc Không.",
                    _ when v.Length > 500 => $"{d.Label} tối đa 500 ký tự.",
                    _ => null,
                };
            if (error is not null) errors[$"CustomFields[{d.Key}]"] = error;
        }
        return errors;
    }

    /// <summary>Ghi câu trả lời của các câu đang hỏi, giữ nguyên câu trả lời cũ của câu đã tắt.</summary>
    public static string? Merge(string? json, IEnumerable<CustomFieldDefinition> defs, IReadOnlyDictionary<string, string?>? values)
    {
        var all = Parse(json);
        foreach (var d in defs.Where(d => d.IsActive))
            if (values?.GetValueOrDefault(d.Key)?.Trim() is { Length: > 0 } v) all[d.Key] = v; else all.Remove(d.Key);
        return all.Count == 0 ? null : JsonSerializer.Serialize(all);
    }

    public static Dictionary<string, string?> Parse(string? json) =>
        string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize<Dictionary<string, string?>>(json) ?? [];

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex NotWord();
}
