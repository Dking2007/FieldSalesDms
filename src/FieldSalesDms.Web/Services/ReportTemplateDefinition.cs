using System.Text.Json;

namespace FieldSalesDms.Web.Services;

/// <summary>Nội dung JSON của ReportTemplate (excel-templates.md §4). "{CompanyName}" trong chữ đầu trang thay bằng cấu hình CompanyName.</summary>
public sealed record ReportTemplateDefinition
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public string Kind { get; init; } = "MonthlySales";
    /// <summary>portrait hoặc landscape.</summary>
    public string Orientation { get; init; } = "portrait";
    public IReadOnlyList<string> LeftHeader { get; init; } = [];
    public IReadOnlyList<string> RightHeader { get; init; } = [];
    public string Title { get; init; } = "";
    public string ProductHeaderPrefix { get; init; } = "";
    public bool ShowVisitCount { get; init; }
    public bool ShowOffDays { get; init; }
    public bool ShowAmount { get; init; } = true;
    public IReadOnlyList<string> Signatures { get; init; } = [];

    public static ReportTemplateDefinition? Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<ReportTemplateDefinition>(json, JsonOptions); }
        catch (JsonException) { return null; }
    }
}
