using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>Chữ trên giao diện cho loại thông báo (glossary.md).</summary>
public static class NoticeLabels
{
    public static string Type(AnnouncementType t) => t switch
    {
        AnnouncementType.NewProduct => "Sản phẩm mới",
        AnnouncementType.PriceChange => "Đổi giá",
        AnnouncementType.Urgent => "Khẩn",
        _ => "Tin công ty",
    };

    public static readonly AnnouncementType[] Order = [AnnouncementType.NewProduct, AnnouncementType.PriceChange, AnnouncementType.CompanyNews, AnnouncementType.Urgent];
}
