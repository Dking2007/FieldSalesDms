namespace FieldSalesDms.Web.Domain;

/// <summary>Khu vực bán hàng: nhóm xã/phường có tên quen thuộc, thường là huyện cũ (BR-153).</summary>
public class SalesArea : IAudited, ITimestamped
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public int BranchId { get; set; }
    public Branch Branch { get; set; } = null!;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<SalesAreaCommune> Communes { get; } = [];
    public List<SalesAreaAssignment> Assignments { get; } = [];

    string IAudited.AuditKey => Name;
}

public class SalesAreaCommune
{
    public int SalesAreaId { get; set; }
    public SalesArea SalesArea { get; set; } = null!;
    public int CommuneId { get; set; }
    public Commune Commune { get; set; } = null!;
}

public enum AreaRole { Primary, Secondary }

/// <summary>Ai phụ trách khu vực nào, từ ngày nào (BR-179, BR-180). ToDate null là đang phụ trách.</summary>
public class SalesAreaAssignment : IAudited
{
    public int Id { get; set; }
    public int SalesAreaId { get; set; }
    public SalesArea SalesArea { get; set; } = null!;
    public Guid RepId { get; set; }
    public AppUser Rep { get; set; } = null!;
    public AreaRole Role { get; set; }
    public DateOnly FromDate { get; set; }
    public DateOnly? ToDate { get; set; }

    string IAudited.AuditKey => SalesArea?.Name ?? SalesAreaId.ToString();
}
