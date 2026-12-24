using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Data.Seed;

/// <summary>Bộ KPI mặc định, chép từ bảng BR-111 trong docs/business-rules.md. Đổi mặc định thì sửa cả hai nơi.</summary>
public static class DefaultKpis
{
    public record Item(string Code, string Name, KpiGroup Group, int Weight, decimal? DefaultTarget, string Unit);

    public static readonly Item[] All =
    [
        new("K01", "Doanh thu", KpiGroup.Result, 25, null, "VND"),
        new("K02", "Sản lượng", KpiGroup.Result, 15, null, "bao"),
        new("K03", "Độ phủ sản phẩm mới", KpiGroup.Result, 10, null, "%"),
        new("K04", "Phiếu đơn / ngày làm việc", KpiGroup.Activity, 8, 15, "phiếu/ngày"),
        new("K05", "Độ phủ điểm bán phụ trách", KpiGroup.Activity, 8, 90, "%"),
        new("K06", "Tỷ lệ thành công", KpiGroup.Activity, 7, 60, "%"),
        new("K07", "Điểm bán mới có đơn", KpiGroup.Activity, 7, 5, "điểm"),
        new("K08", "Phiếu đúng vị trí", KpiGroup.Discipline, 6, 90, "%"),
        new("K09", "Chốt ngày đúng hạn", KpiGroup.Discipline, 4, 100, "%"),
        new("K10", "Kế hoạch", KpiGroup.Discipline, 4, 90, "%"),
        new("K11", "Hồ sơ", KpiGroup.Discipline, 3, 100, "%"),
        new("K12", "Độ chính xác kiểm kê", KpiGroup.Discipline, 3, 99, "%"),
    ];

    /// <summary>K01, K02 dùng mốc tự tính (BR-114), K03 so với trung bình toàn phòng: không đặt mục tiêu tay.</summary>
    public static bool IsAutoTarget(string code) => code is "K01" or "K02" or "K03";

    public static string NameOf(string code) => All.FirstOrDefault(k => k.Code == code)?.Name ?? "";
}
