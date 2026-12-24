namespace FieldSalesDms.Web.Services;

/// <summary>
/// Bộ lọc phân hiệu trên các màn văn phòng (BR-51): chưa chọn gì thì Giám sát mở sẵn phân hiệu được giao;
/// chọn "Tất cả phân hiệu" gửi tham số rỗng nên vẫn xem cả phòng.
/// </summary>
public static class BranchFilter
{
    /// <param name="narrower">Đã lọc hẹp hơn (một chuyên viên, một khu vực) thì không chọn sẵn phân hiệu, để không giấu mất kết quả.</param>
    public static int? Resolve(HttpRequest request, string key, int? bound, UserScope s, bool narrower = false) =>
        bound ?? (narrower || request.Query.ContainsKey(key) ? null : s.DefaultBranchId);

    /// <summary>Giá trị đưa vào đường dẫn: rỗng nghĩa là đã chọn cả phòng, để lần tải sau không quay về mặc định.</summary>
    public static string Arg(int? branchId) => branchId?.ToString() ?? "";
}

/// <summary>Hàng chip lọc phân hiệu (_BranchFilter). Drop: tham số chỉ có nghĩa với phân hiệu cũ, bỏ khi đổi (ví dụ người đang chọn).</summary>
public sealed record BranchChips(IReadOnlyList<(int Id, string Name)> Items, int? Current, string Key = "phanHieu", string All = "Tất cả phân hiệu", string Label = "Lọc theo phân hiệu", string Css = "", string[]? Drop = null)
{
    /// <summary>Trang số mấy, dòng đang mở: luôn bỏ khi đổi bộ lọc.</summary>
    public static readonly string[] PageKeys = ["p", "trang", "handler", "id", "ke-hoach"];
}
