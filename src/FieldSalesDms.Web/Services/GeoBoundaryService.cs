using System.Text.RegularExpressions;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Ranh giới tỉnh, xã (GeoJSON trong data/geo, chép ra thư mục geo cạnh ứng dụng). Không có file thì trả null: bản đồ vẽ chấm tại trọng tâm, không tự vẽ ranh giới.
/// Tên file chỉ gồm chữ thường, số, gạch ngang và đuôi .geojson (chặn đi ra ngoài thư mục).
/// </summary>
public partial class GeoBoundaryService(IConfiguration config)
{
    public const string Provinces = "provinces.geojson";

    [GeneratedRegex("^[a-z0-9-]+\\.geojson$")]
    public static partial Regex SafeName();

    public string Directory => config["Geo:Directory"] is { Length: > 0 } d ? d : Path.Combine(AppContext.BaseDirectory, "geo");

    public static string CommunesOf(string provinceCode) => $"communes-{provinceCode.Trim().ToLowerInvariant()}.geojson";

    /// <summary>Đường dẫn file khi tên hợp lệ và file có; ngược lại null.</summary>
    public string? Resolve(string? name)
    {
        if (name is null || !SafeName().IsMatch(name)) return null;
        var path = Path.Combine(Directory, name);
        return File.Exists(path) ? path : null;
    }

    /// <summary>Tên file nếu có, để trình duyệt tải ở /geo/{tên}; không có thì null.</summary>
    public string? Available(string name) => Resolve(name) is null ? null : name;
}
