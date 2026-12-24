namespace FieldSalesDms.Web.Domain;

/// <summary>Phân hiệu: văn phòng bán hàng ở một tỉnh.</summary>
public class Branch : IAudited, ITimestamped
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int ProvinceId { get; set; }
    public Province Province { get; set; } = null!;
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }

    string IAudited.AuditKey => Name;
}

/// <summary>Phân hiệu giao cho một Giám sát. Không có dòng nào nghĩa là phụ trách cả phòng (BR-51).</summary>
public class SupervisorBranch
{
    public Guid UserId { get; set; }
    public int BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
}

/// <summary>Chứng từ của một chuyên viên, để ScopeService.ByRep lọc chung.</summary>
public interface IRepOwned
{
    Guid RepId { get; }
}
