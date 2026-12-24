using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Data.Seed;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Sửa mẫu báo cáo giấy trên tab "Mẫu báo cáo" của A13 (excel-templates.md §4). Mỗi lần lưu có nhật ký (BR-61).</summary>
public class ReportTemplateService(AppDbContext db, IAuditContext audit, IClock clock)
{
    public static string Title(string kind) => kind switch
    {
        "MonthlySales" => "Báo cáo bán hàng tháng",
        "CustomerList" => "Danh sách khách hàng",
        "MonthSummary" => "Báo cáo tổng hợp tháng",
        _ => "Mẫu báo cáo",
    };

    public async Task<List<ReportTemplateDefinition>> ListAsync()
    {
        var saved = await db.ReportTemplates.AsNoTracking().ToDictionaryAsync(t => t.Kind, t => t.Definition);
        return DefaultReportTemplates.All.Select(d => (saved.TryGetValue(d.Kind, out var json) ? ReportTemplateDefinition.Parse(json) : null) ?? d).ToList();
    }

    /// <summary>Trả câu lỗi tiếng Việt hoặc null.</summary>
    public async Task<string?> SaveAsync(ReportTemplateDefinition d, string? reason)
    {
        if (DefaultReportTemplates.All.All(t => t.Kind != d.Kind)) return "Không tìm thấy mẫu báo cáo này.";
        if (string.IsNullOrWhiteSpace(d.Title)) return "Chưa nhập tiêu đề.";
        if (d.Orientation is not ("portrait" or "landscape")) return "Chọn khổ giấy đứng hoặc ngang.";
        if (d.Signatures.Count > 4) return "Tối đa 4 ô ký.";
        if (d.LeftHeader.Count > 4 || d.RightHeader.Count > 4) return "Mỗi bên đầu trang tối đa 4 dòng.";
        var t = await db.ReportTemplates.FirstOrDefaultAsync(x => x.Kind == d.Kind);
        if (t is null) db.ReportTemplates.Add(t = new ReportTemplate { Kind = d.Kind });
        var json = DefaultReportTemplates.Json(d);
        if (t.Definition == json) return null;
        t.Definition = json;
        t.UpdatedById = audit.UserId;
        t.UpdatedAtUtc = clock.UtcNow;
        audit.Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        await db.SaveChangesAsync();
        return null;
    }

    public Task<string?> ResetAsync(string kind) =>
        SaveAsync(DefaultReportTemplates.Of(kind) with { }, "Khôi phục mẫu mặc định");
}
