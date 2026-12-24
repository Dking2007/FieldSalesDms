using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services.Lifecycle;

/// <summary>
/// Dữ liệu để tính nhãn một điểm bán. CreatedOn, LastVisitOn là ngày nghiệp vụ (giờ Việt Nam) của CreatedAtUtc, LastVisitAtUtc.
/// HasCurrentNewProduct: job đêm ghi; AnyProductIsNew: đang có sản phẩm nào trong thời gian MỚI.
/// </summary>
public sealed record LabelInput(DateOnly CreatedOn, DateOnly? LastVisitOn, LifecycleStage Stage, string? LicenseNo, DateOnly? LicenseExpiry,
    bool IsVerified, bool HasCurrentNewProduct, bool AnyProductIsNew, DateOnly? ComebackUntil);

/// <summary>
/// Nhãn trạng thái (BR-102, 132). Hàm thuần, tính mỗi lần đọc: "Mới" và "Chưa xác minh" vì vậy luôn đúng ngay (BR-103).
/// Giao diện hiện bằng biểu tượng trong icons.svg kèm chữ, không emoji.
/// </summary>
public static class OutletLabelRules
{
    public const int LicenseWarnDays = 30;

    public static OutletLabels Compute(LabelInput o, DateOnly today, int newOutletDays, int staleOutletDays)
    {
        var l = OutletLabels.None;
        if (today.DayNumber - o.CreatedOn.DayNumber <= newOutletDays) l |= OutletLabels.New;
        if (today.DayNumber - (o.LastVisitOn ?? o.CreatedOn).DayNumber > staleOutletDays) l |= OutletLabels.Stale;
        if (o.Stage == LifecycleStage.Dormant) l |= OutletLabels.Dormant;
        if (string.IsNullOrWhiteSpace(o.LicenseNo) || o.LicenseExpiry is { } exp && exp.DayNumber - today.DayNumber <= LicenseWarnDays) l |= OutletLabels.License;
        if (!o.IsVerified) l |= OutletLabels.Unverified;
        if (o.AnyProductIsNew && !o.HasCurrentNewProduct) l |= OutletLabels.NoNewProduct;
        if (o.ComebackUntil is { } until && until >= today) l |= OutletLabels.Comeback;
        return l;
    }

    private static readonly (OutletLabels Flag, string Text, string Icon)[] All =
    [
        (OutletLabels.New, "Mới", "spark"),
        (OutletLabels.Stale, "Lâu chưa ghé", "clock"),
        (OutletLabels.Dormant, "Ngủ đông", "moon"),
        (OutletLabels.License, "Giấy phép", "file"),
        (OutletLabels.Unverified, "Chưa xác minh", "help"),
        (OutletLabels.NoNewProduct, "Chưa có sản phẩm mới", "star"),
        (OutletLabels.Comeback, "Quay lại", "refresh"),
    ];

    /// <summary>Chữ (theo glossary) và tên biểu tượng của từng nhãn đang bật, theo thứ tự cố định.</summary>
    public static IReadOnlyList<(OutletLabels Flag, string Text, string Icon)> Display(OutletLabels l) => All.Where(x => l.HasFlag(x.Flag)).ToList();
}
