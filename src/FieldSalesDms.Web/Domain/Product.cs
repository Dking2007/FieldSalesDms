namespace FieldSalesDms.Web.Domain;

/// <summary>Vòng đời sản phẩm (BR-145). Ba trạng thái đầu tự tính theo ngày ra mắt, hai trạng thái sau đặt tay.</summary>
public enum ProductStatus { Draft, New, Regular, StopReceiving, Discontinued }

public class Product : IAudited, ITimestamped
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Tiêu đề cột trong báo cáo mẫu giấy.</summary>
    public string ShortName { get; set; } = "";
    /// <summary>Tên gọi khác trong sổ cũ, để nhận ra khi nạp Excel.</summary>
    public List<string> Aliases { get; set; } = [];
    public string Unit { get; set; } = "bao";
    /// <summary>Số bao trong một cây.</summary>
    public int PackSize { get; set; } = 10;
    public decimal Price { get; set; }
    /// <summary>Luôn có cột trong báo cáo dù tháng đó không bán.</summary>
    public bool ShowInReportAlways { get; set; }
    public DateOnly? LaunchDate { get; set; }
    public string? ImagePath { get; set; }
    public string? Description { get; set; }
    public string? SellingPoints { get; set; }
    public ProductStatus Status { get; set; } = ProductStatus.Regular;
    public int SortOrder { get; set; }
    public string? CustomFields { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    string IAudited.AuditKey => Name;
}
