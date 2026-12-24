using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services.Import;

/// <summary>Một loại file nạp được: đường dẫn, tên hiện trên trang, nơi xem kết quả. No là thứ tự nạp ban đầu (BR-184), 0 là nạp thường xuyên.</summary>
public record ImportSlot(int No, ImportKind Kind, string Slug, string Title, string Hint, string ResultHref)
{
    public string Href => "/admin/import/" + Slug;

    public static readonly IReadOnlyList<ImportSlot> All =
    [
        new(1, ImportKind.BranchesAndAreas, "phan-hieu", "Phân hiệu và khu vực", "Tên, tỉnh, các xã phụ trách", "/admin/catalog/areas"),
        new(2, ImportKind.Distributors, "nha-phan-phoi", "Nhà phân phối", "Tên, địa chỉ kho, giấy phép", "/admin/distributors"),
        new(3, ImportKind.Products, "san-pham", "Sản phẩm và giá", "Mã, tên, giá một bao", "/admin/catalog/products"),
        new(4, ImportKind.Reps, "chuyen-vien", "Chuyên viên", "Họ tên, điện thoại, khu vực", "/admin/users"),
        new(5, ImportKind.LegacyOutlets, "diem-ban", "Điểm bán cũ", "Chép từ sổ khách hàng", "/admin/outlets"),
        new(6, ImportKind.DistributorOpeningStock, "ton-dau", "Tồn đầu tại nhà phân phối", "Số bao từng sản phẩm ngày bắt đầu", "/admin/distributors"),
        new(0, ImportKind.DistributorShipments, "cong-ty-xuat", "Phiếu công ty xuất", "Nhiều phiếu một lần", "/admin/distributors/entries"),
    ];

    public static ImportSlot Of(ImportKind kind) => All.Single(x => x.Kind == kind);
}
