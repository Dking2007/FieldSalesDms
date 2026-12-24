namespace FieldSalesDms.Web.Domain;

/// <summary>
/// Bảng tổng hợp sẵn cho màn Thị trường (market-intelligence §1, §4): số bao bán theo <b>ngày × chuyên viên × sản phẩm × loại điểm bán</b>.
/// Tuần, tháng, quý, năm đều cộng từ ngày nên mọi cấp luôn khớp nhau (BR-221). Phân hiệu, khu vực của chuyên viên lấy lúc đọc
/// (<c>AppUser.BranchId</c>, như Báo cáo tổng hợp và Diễn biến). Dòng sổ cũ (<see cref="IsLegacy"/>, BR-152a) ghi theo tháng (<see cref="Date"/> là ngày 1),
/// chỉ làm nền mùa vụ cho dự báo, không bao giờ vào số đã bán.
/// </summary>
public class SalesCube : IRepOwned
{
    public long Id { get; set; }
    /// <summary>Ngày nghiệp vụ của phiếu; dòng sổ cũ là ngày 1 của tháng.</summary>
    public DateOnly Date { get; set; }
    public Guid RepId { get; set; }
    public int ProductId { get; set; }
    public OutletType OutletType { get; set; }
    public int Quantity { get; set; }
    public decimal Revenue { get; set; }
    /// <summary>Số phiếu đơn có sản phẩm này trong nhóm (cộng qua ngày được).</summary>
    public int OrderCount { get; set; }
    /// <summary>Số điểm bán khác nhau trong nhóm của ngày đó; không cộng qua ngày.</summary>
    public int OutletCount { get; set; }
    public bool IsLegacy { get; set; }
}
