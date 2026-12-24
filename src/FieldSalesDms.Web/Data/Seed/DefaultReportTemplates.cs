using System.Text.Json;
using FieldSalesDms.Web.Services;

namespace FieldSalesDms.Web.Data.Seed;

/// <summary>Mẫu mặc định của các báo cáo theo mẫu giấy (excel-templates.md §4). Seeder thêm loại còn thiếu, không ghi đè bản đã sửa.</summary>
public static class DefaultReportTemplates
{
    public static readonly ReportTemplateDefinition MonthlySales = new()
    {
        Kind = "MonthlySales", Orientation = "portrait",
        LeftHeader = ["{CompanyName}", "Phòng Thị trường"], RightHeader = ["CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM", "Độc lập - Tự do - Hạnh phúc"],
        Title = "BÁO CÁO BÁN HÀNG: THỊ TRƯỜNG", ShowVisitCount = false, ShowOffDays = false, ShowAmount = true,
        Signatures = ["Xác nhận của trưởng tuyến", "Xác nhận nhà phân phối", "Người báo cáo"],
    };

    public static readonly ReportTemplateDefinition CustomerList = new()
    {
        Kind = "CustomerList", Orientation = "landscape",
        LeftHeader = ["{CompanyName}", "Phòng Thị trường"], RightHeader = ["CỘNG HÒA XÃ HỘI CHỦ NGHĨA VIỆT NAM", "Độc lập - Tự do - Hạnh phúc"],
        Title = "DANH SÁCH KHÁCH HÀNG", Signatures = [],
    };

    public static readonly ReportTemplateDefinition MonthSummary = new()
    {
        Kind = "MonthSummary", Orientation = "landscape", LeftHeader = ["{CompanyName}", "Phòng Thị trường"], RightHeader = [],
        Title = "BÁO CÁO TỔNG HỢP THÁNG", Signatures = [],
    };

    public static readonly IReadOnlyList<ReportTemplateDefinition> All = [MonthlySales, CustomerList, MonthSummary];

    public static ReportTemplateDefinition Of(string kind) => All.FirstOrDefault(t => t.Kind == kind) ?? MonthlySales;

    public static string Json(ReportTemplateDefinition d) => JsonSerializer.Serialize(d, ReportTemplateDefinition.JsonOptions);
}
