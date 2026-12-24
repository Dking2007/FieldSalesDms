namespace FieldSalesDms.Web.Domain;

/// <summary>Tỉnh, thành phố theo danh mục hành chính (sau sáp nhập 7/2025).</summary>
public class Province : ITimestamped
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<Commune> Communes { get; } = [];
}

/// <summary>Xã, phường.</summary>
public class Commune : ITimestamped
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    /// <summary>Tên bỏ dấu, để tìm (BR-92).</summary>
    public string SearchText { get; set; } = "";
    public int ProvinceId { get; set; }
    public Province Province { get; set; } = null!;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<CommuneAlias> Aliases { get; } = [];
}

/// <summary>Tên xã trước sáp nhập, để nhận ra địa chỉ trong sổ cũ.</summary>
public class CommuneAlias
{
    public int Id { get; set; }
    public int CommuneId { get; set; }
    public Commune Commune { get; set; } = null!;
    public string OldName { get; set; } = "";
    public string? OldDistrict { get; set; }
}
