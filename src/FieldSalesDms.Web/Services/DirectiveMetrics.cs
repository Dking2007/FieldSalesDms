using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Loại cách đo của hướng xử lý. Không có chỉ số bán của từng chuyên viên (BR-114: không giao chỉ tiêu).</summary>
public enum DirectiveMetric { Manual, NewProductCoveragePct, ReceivedQty, OpenSupplementRequests }

/// <summary>
/// Cách đo hướng xử lý (BR-172), viết thành chuỗi: "Manual", "NewProductCoveragePct:{productId}", "ReceivedQty", "OpenSupplementRequests".
/// Số đo của cả phòng, không lọc theo người xem: độ phủ sản phẩm mới BR-85, số bao nhận trong tháng, yêu cầu bổ sung còn mở (càng ít càng tốt).
/// </summary>
public class DirectiveMetrics(AppDbContext db, CoverageService coverage)
{
    public static readonly IReadOnlyList<(DirectiveMetric Kind, string Label)> Kinds =
    [
        (DirectiveMetric.Manual, "Tự ghi kết quả"),
        (DirectiveMetric.NewProductCoveragePct, "Độ phủ sản phẩm mới (%)"),
        (DirectiveMetric.ReceivedQty, "Số bao cả phòng nhận trong tháng"),
        (DirectiveMetric.OpenSupplementRequests, "Yêu cầu bổ sung còn mở (càng ít càng tốt)"),
    ];

    /// <summary>Đọc chuỗi cách đo; sai dạng thì null.</summary>
    public static (DirectiveMetric Kind, int? ProductId)? Parse(string? metric)
    {
        if (string.IsNullOrWhiteSpace(metric)) return null;
        var parts = metric.Split(':', 2);
        if (!Enum.TryParse<DirectiveMetric>(parts[0], ignoreCase: false, out var kind) || !Enum.IsDefined(kind)) return null;
        if (kind == DirectiveMetric.NewProductCoveragePct)
            return parts.Length == 2 && int.TryParse(parts[1], out var pid) && pid > 0 ? (kind, pid) : null;
        return parts.Length == 1 ? (kind, null) : null;
    }

    public static bool IsValid(string? metric) => Parse(metric) is not null;

    public static string Format(DirectiveMetric kind, int? productId) => kind == DirectiveMetric.NewProductCoveragePct ? $"{kind}:{productId}" : kind.ToString();

    public static bool LowerIsBetter(string metric) => Parse(metric)?.Kind == DirectiveMetric.OpenSupplementRequests;

    public static string Label(string metric, string? productName = null) => Parse(metric) is { } p
        ? p.Kind == DirectiveMetric.NewProductCoveragePct && productName is not null ? $"Độ phủ {productName} (%)" : Kinds.First(k => k.Kind == p.Kind).Label
        : "";

    /// <summary>Đạt hay chưa: yêu cầu bổ sung còn mở thì kết quả ≤ mức đặt ra; loại khác kết quả ≥ mức. Thiếu số thì null.</summary>
    public static bool? IsAchieved(SessionDirective d) => d.TargetValue is not { } t || d.ActualValue is not { } a ? null
        : LowerIsBetter(d.Metric) ? a <= t : a >= t;

    /// <summary>Số đo của hướng xử lý trong tháng (year, month) tính đến asOf. Tự ghi thì trả số đang có.</summary>
    public async Task<decimal?> ComputeAsync(SessionDirective d, int year, int month, DateOnly asOf, CancellationToken ct = default)
    {
        if (Parse(d.Metric) is not { } m) return null;
        var (from, to) = (new DateOnly(year, month, 1), MonthClose.LastDay(year, month));
        if (asOf < to) to = asOf;
        switch (m.Kind)
        {
            case DirectiveMetric.NewProductCoveragePct:
                return (await coverage.ForProductAsync(UserScope.System, m.ProductId!.Value, CoverageGroup.Total, asOf))?.Total.Percent;
            case DirectiveMetric.ReceivedQty:
                return await db.StockReceiptLines.Where(l => !l.StockReceipt.IsDeleted && l.StockReceipt.BusinessDate >= from && l.StockReceipt.BusinessDate <= to)
                    .SumAsync(l => (int?)l.Quantity, ct) ?? 0;
            case DirectiveMetric.OpenSupplementRequests:
                return await db.SupplementRequests.CountAsync(r => r.Status == SupplementStatus.Open || r.Status == SupplementStatus.Responded || r.Status == SupplementStatus.Returned, ct);
            default:
                return d.ActualValue;
        }
    }
}
