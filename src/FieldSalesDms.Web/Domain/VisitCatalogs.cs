namespace FieldSalesDms.Web.Domain;

/// <summary>Lý do không bán, chuyên viên chọn trên phiếu đơn (BR-31).</summary>
public class NoSaleReason : IAudited, ITimestamped
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Chọn lý do này thì phải ghi thêm, ví dụ "Khác".</summary>
    public bool RequiresNote { get; set; }
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    string IAudited.AuditKey => Name;
}

/// <summary>Câu ghi chú nhanh, chạm là điền vào phiếu (BR-95).</summary>
public class QuickNote : IAudited, ITimestamped
{
    public int Id { get; set; }
    public string Text { get; set; } = "";
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    string IAudited.AuditKey => Text;
}
