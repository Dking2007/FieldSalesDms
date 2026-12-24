namespace FieldSalesDms.Web.Services;

/// <summary>
/// Bảng màu dịu cho sản phẩm trên Diễn biến và Báo cáo theo ngày (quyết định "Diễn biến tuần ít số hơn", 2026-12-15): mỗi sản phẩm một màu theo thứ tự hiện,
/// không dùng đỏ, xanh lá đậm vì hai màu đó dành cho tăng, giảm.
/// </summary>
public static class ChartPalette
{
    public static readonly string[] Products = ["#4A67A8", "#C08A3E", "#6E8F72", "#8C6FA8", "#4E8C99", "#A86B7A", "#7D8597", "#9A8F5A"];

    public static string Of(int index) => Products[index % Products.Length];

    public const string Up = "#1E7A46", Down = "#B4413C", Flat = "#64748B", Main = "#2F4F8F", LastYear = "#8A94A6", Forecast = "#556275", Option = "#2E8B57";
}
