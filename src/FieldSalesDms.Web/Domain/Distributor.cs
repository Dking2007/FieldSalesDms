namespace FieldSalesDms.Web.Domain;

public enum DistributorStatus { Registering, Active, Suspended, Stopped }

/// <summary>Nhà phân phối, khách hàng của công ty ở tỉnh (BR-186, BR-187).</summary>
public class Distributor : IAudited, ITimestamped
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Tỉnh của phân hiệu.</summary>
    public int ProvinceId { get; set; }
    public Province Province { get; set; } = null!;
    public int BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
    public string? Address { get; set; }
    public string? ContactName { get; set; }
    public string? Phone { get; set; }
    public double? Lat { get; set; }
    public double? Lng { get; set; }
    public string? LicenseNo { get; set; }
    public string? LicensePhotoPath { get; set; }
    public DateOnly? LicenseExpiresOn { get; set; }
    public DistributorStatus Status { get; set; }
    /// <summary>Lần đầu được duyệt, mốc để tính hạn báo bán ra.</summary>
    public DateTime? ActivatedAtUtc { get; set; }
    public string? Note { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<DistributorWarehouse> Warehouses { get; } = [];

    string IAudited.AuditKey => Name;
}

/// <summary>Kho để chuyên viên đến lấy hàng (BR-22). Mỗi nhà phân phối luôn có ít nhất một kho đang dùng.</summary>
public class DistributorWarehouse : IAudited
{
    public int Id { get; set; }
    public int DistributorId { get; set; }
    public Distributor Distributor { get; set; } = null!;
    public string Name { get; set; } = "";
    public string? Address { get; set; }
    public double? Lat { get; set; }
    public double? Lng { get; set; }
    public bool IsActive { get; set; } = true;

    string IAudited.AuditKey => Name;
}

/// <summary>Số bao còn ở nhà phân phối cuối ngày AsOf, mốc để cộng trừ về sau (BR-184, BR-190).</summary>
public class DistributorOpeningStock : IAudited
{
    public int Id { get; set; }
    public int DistributorId { get; set; }
    public Distributor Distributor { get; set; } = null!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public DateOnly AsOf { get; set; }
    public int Quantity { get; set; }

    string IAudited.AuditKey => $"{Distributor?.Name}, {Product?.Name}";
}
