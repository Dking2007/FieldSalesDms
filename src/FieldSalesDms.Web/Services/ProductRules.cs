using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Sản phẩm MỚI (BR-84): từ ngày ra mắt đến hết ngày thứ NewProductDays − 1. Tính thẳng từ LaunchDate (chưa có job vòng đời sản phẩm, câu hỏi mở 19),
/// nên trạng thái lưu trong Product.Status có thể cũ. Ngừng bán thì không còn MỚI.
/// </summary>
public static class ProductRules
{
    public static bool IsNew(Product p, DateOnly today, int newProductDays) =>
        p.Status != ProductStatus.Discontinued && p.LaunchDate is { } d && d <= today && today < d.AddDays(newProductDays);

    /// <summary>Còn mấy ngày nữa thì hết nhãn MỚI (ngày cuối còn 1), null khi không MỚI.</summary>
    public static int? DaysLeftAsNew(Product p, DateOnly today, int newProductDays) =>
        IsNew(p, today, newProductDays) ? p.LaunchDate!.Value.AddDays(newProductDays).DayNumber - today.DayNumber : null;

    /// <summary>Chuyên viên thấy và chào được: chưa ngừng bán, đã tới ngày ra mắt (sản phẩm không có ngày ra mắt thì theo trạng thái).</summary>
    public static bool IsOnSale(Product p, DateOnly today) =>
        p.Status != ProductStatus.Discontinued && (p.LaunchDate is { } d ? d <= today : p.Status != ProductStatus.Draft);
}
