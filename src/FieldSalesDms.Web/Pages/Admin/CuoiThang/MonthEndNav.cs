using System.Globalization;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;

namespace FieldSalesDms.Web.Pages.Admin.CuoiThang;

/// <summary>Danh sách chuyên viên bên trái trang đối chiếu; Current = bản đang mở.</summary>
public sealed record SettlementListView(MonthEndNav Nav, IReadOnlyList<SettlementRow> Rows, IReadOnlyList<Branch> Branches, int? BranchId, int? Current);

/// <summary>
/// Bốn bước cuối tháng (A22, A28, A16): Kiểm kê → Đối chiếu tháng → Báo cáo mẫu giấy → Chốt sổ. Tháng ghi bằng tham số "thang" = yyyy-MM,
/// mặc định là tháng trước (việc cuối tháng làm vào đầu tháng sau).
/// </summary>
public sealed record MonthEndNav(int Step, int Year, int Month)
{
    public string Key => $"{Year:0000}-{Month:00}";
    public string Label => $"{Month:00}/{Year}";

    public static readonly (string Title, string Href)[] Steps =
    [
        ("Kiểm kê", "/admin/cuoi-thang"), ("Đối chiếu tháng", "/admin/cuoi-thang"), ("Báo cáo mẫu giấy", "/admin/cuoi-thang/mau-giay"), ("Chốt sổ", "/admin/cuoi-thang/chot-so"),
    ];

    /// <summary>Đọc "yyyy-MM"; sai hoặc trống thì tháng trước của hôm nay.</summary>
    public static (int Year, int Month) Parse(string? thang, DateOnly today)
    {
        if (DateOnly.TryParseExact(thang + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year is >= 2000 and <= 2100) return (d.Year, d.Month);
        var prev = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
        return (prev.Year, prev.Month);
    }

    /// <summary>Xem màn cuối tháng: người đối chiếu, chốt sổ hoặc người xem báo cáo (Giám sát chỉ xem, BR-54).</summary>
    public static bool CanView(UserScope s) => s.Can(Perm.SettlementManage) || s.Can(Perm.MonthClose) || s.Can(Perm.ReportsView);
}
