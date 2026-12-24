namespace FieldSalesDms.Web.Domain;

/// <summary>Một tham số cấu hình (business-rules.md mục Cấu hình). Giá trị lưu dạng chuỗi, đọc qua SettingService.</summary>
public class Setting : IAudited
{
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";

    /// <summary>Mô tả tiếng Việt hiện trên màn Thiết lập.</summary>
    public string Label { get; set; } = "";

    /// <summary>Nhóm KPI chỉ Trưởng phòng sửa được.</summary>
    public bool AdminOnly { get; set; }

    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    string IAudited.AuditKey => Key;
}
