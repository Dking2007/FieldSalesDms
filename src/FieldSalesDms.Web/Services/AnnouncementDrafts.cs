using System.Globalization;
using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>Nội dung bản nháp thông báo phần mềm tự soạn (BR-83, BR-84). Hàm thuần; văn phòng sửa rồi mới đăng.</summary>
public static class AnnouncementDrafts
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    /// <summary>"15.500đ".</summary>
    public static string Money(decimal v) => v.ToString("#,0", Vi) + "đ";

    public static Announcement PriceChange(Product p, decimal oldPrice, decimal newPrice, DateOnly effective)
    {
        var a = Draft(AnnouncementType.PriceChange, p);
        FillPriceChange(a, p, oldPrice, newPrice, effective);
        return a;
    }

    /// <summary>Viết lại nội dung bản nháp đổi giá đang có (giá cũ giữ theo lần soạn đầu).</summary>
    public static void FillPriceChange(Announcement a, Product p, decimal oldPrice, decimal newPrice, DateOnly effective)
    {
        var diff = newPrice - oldPrice;
        var verb = diff >= 0 ? "tăng" : "giảm";
        a.Title = Cut($"{p.Name} {verb} {Money(Math.Abs(diff))} từ {effective:dd/MM}", 120);
        a.Body = $"Từ {effective:dd/MM/yyyy}, giá {p.Name} đổi từ {Money(oldPrice)} thành {Money(newPrice)} một {Unit(p)}. Báo trước cho điểm bán ở lượt ghé tới.";
    }

    public static Announcement NewProduct(Product p, DateOnly today)
    {
        var a = Draft(AnnouncementType.NewProduct, p);
        var from = p.LaunchDate ?? today;
        a.Title = Cut($"Ra mắt {p.Name} từ {from:dd/MM}", 120);
        var body = $"{p.Name} bán từ {from:dd/MM/yyyy}, giá {Money(p.Price)} một {Unit(p)}.";
        if (!string.IsNullOrWhiteSpace(p.SellingPoints)) body += $" Điểm nổi bật khi chào hàng: {p.SellingPoints.Trim()}";
        a.Body = Cut(body, 4000);
        a.ImagePath = p.ImagePath;
        return a;
    }

    private static Announcement Draft(AnnouncementType type, Product p) => new()
    {
        Type = type, ProductId = p.Id == 0 ? null : p.Id, Status = AnnouncementStatus.Draft, IsAutoDraft = true, RequireAck = false,
    };

    private static string Unit(Product p) => string.IsNullOrWhiteSpace(p.Unit) ? "bao" : p.Unit;
    private static string Cut(string s, int max) => s.Length > max ? s[..max] : s;
}
