namespace FieldSalesDms.Web.Domain;

public enum CustomFieldEntity { Outlet, Product }
public enum CustomFieldType { Text, Number, Date, Select, Bool }

/// <summary>Một câu hỏi thêm trên hồ sơ điểm bán hoặc sản phẩm. Câu trả lời nằm ở cột CustomFields (jsonb) của đối tượng.</summary>
public class CustomFieldDefinition : IAudited, ITimestamped
{
    public int Id { get; set; }
    public CustomFieldEntity EntityType { get; set; }
    /// <summary>Khóa trong jsonb, sinh một lần từ câu hỏi, đổi câu hỏi không đổi khóa.</summary>
    public string Key { get; set; } = "";
    public string Label { get; set; } = "";
    public CustomFieldType FieldType { get; set; }
    /// <summary>Các lựa chọn của kiểu Select.</summary>
    public List<string> Options { get; set; } = [];
    public bool IsRequired { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    string IAudited.AuditKey => Label;
}
