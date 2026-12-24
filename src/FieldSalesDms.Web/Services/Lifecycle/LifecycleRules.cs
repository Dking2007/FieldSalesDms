using FieldSalesDms.Web.Domain;
using static FieldSalesDms.Web.Domain.LifecycleStage;

namespace FieldSalesDms.Web.Services.Lifecycle;

/// <summary>
/// Đầu vào tính giai đoạn của một điểm. SaleDays: ngày có đơn bán đã vào sổ, chưa hủy, mỗi ngày một lần, mới nhất trước.
/// OffDays: ngày Nghỉ của chuyên viên phụ trách. PendingSince: ngày nghiệp vụ đêm đầu thấy điều kiện xuống.
/// </summary>
public sealed record LifecycleInput(LifecycleStage Current, LifecycleStage? PendingStage, DateOnly? PendingSince,
    DateOnly CreatedOn, IReadOnlyList<DateOnly> SaleDays, IReadOnlySet<DateOnly> OffDays,
    int UnsoldVisitsWhileProspect, DateOnly Today);

/// <summary>Kết quả một đêm. Changed: giai đoạn đổi (ghi OutletStageHistory). Comeback: Ngủ đông/Mất mua lại (BR-132).</summary>
public sealed record LifecycleOutcome(LifecycleStage Stage, LifecycleStage? PendingStage, DateOnly? PendingSince,
    bool Changed, bool Comeback, bool SuggestArchive, CycleInfo Cycle, int? DaysSinceSale, int AtRiskThreshold);

/// <summary>
/// Giai đoạn điểm bán (BR-130..132, 137, 160; lifecycle.md §1.1, §1.4 bước 7). Hàm thuần.
/// Lên (có đơn) áp dụng ngay; xuống cần điều kiện đúng 2 đêm liên tiếp, chạy lại cùng ngày nghiệp vụ không tính là đêm thứ hai.
/// Đóng cửa, Lưu trữ chỉ đặt tay.
/// </summary>
public static class LifecycleRules
{
    public const int ProspectArchiveDays = 90;

    /// <summary>Mức độ xấu: Tiềm năng −1, Mới/Đang mua 0, Có nguy cơ 1, Ngủ đông 2, Mất 3.</summary>
    public static int Severity(LifecycleStage st) => st switch
    {
        Prospect => -1,
        New or Active => 0,
        AtRisk => 1,
        Dormant => 2,
        Lost => 3,
        _ => 4,
    };

    /// <summary>Giai đoạn đúng theo dữ liệu hôm nay (chưa xét chống nhảy). d: số ngày từ lần mua gần nhất.</summary>
    public static LifecycleStage Target(LifecycleInput i, CycleInfo c, LifecycleSettings s, out int? d, out int threshold)
    {
        threshold = PurchaseCycle.AtRiskThreshold(c.CycleDays, s.AtRiskMinDays, s.AtRiskMaxDays);
        d = null;
        if (i.SaleDays.Count == 0) return Prospect;
        d = PurchaseCycle.DaysBetween(i.SaleDays[0], i.Today, i.OffDays);
        if (d > s.LostOutletDays) return Lost;
        if (d > s.DormantOutletDays) return Dormant;
        if (d > threshold) return AtRisk;
        var first = i.SaleDays[^1];
        var from = i.Today.AddDays(-90);
        var daysIn90 = i.SaleDays.Count(x => x > from);
        return i.Today.DayNumber - first.DayNumber < s.OnboardingDays && daysIn90 < 3 ? New : Active;
    }

    public static LifecycleOutcome Evaluate(LifecycleInput i, LifecycleSettings s)
    {
        var cycle = PurchaseCycle.Compute(i.SaleDays, i.OffDays, s.DefaultOrderCycleDays);
        var target = Target(i, cycle, s, out var d, out var threshold);
        if (i.Current is Closed or Archived) return new(i.Current, null, null, false, false, false, cycle, d, threshold);

        // Tiềm năng không bao giờ là "xuống": có đơn đầu tiên, hoặc hủy hết đơn quay về Tiềm năng, đều áp dụng ngay
        var down = i.Current != Prospect && target != Prospect && Severity(target) > Severity(i.Current);
        if (!down)
        {
            var comeback = i.Current is Dormant or Lost && Severity(target) == 0;
            return new(target, null, null, target != i.Current, comeback, SuggestArchive(i, target, s), cycle, d, threshold);
        }
        // Đã đúng từ một đêm TRƯỚC → đêm thứ hai: chuyển tới giai đoạn của đêm nay (có thể nhảy cấp)
        if (i.PendingStage is not null && i.PendingSince is { } since && since < i.Today)
            return new(target, null, null, true, false, false, cycle, d, threshold);
        // Đêm đầu (hoặc chạy lại cùng ngày): chỉ ghi chờ, giữ ngày đêm đầu
        return new(i.Current, target, i.PendingSince ?? i.Today, false, false, false, cycle, d, threshold);
    }

    /// <summary>
    /// BR-160 "lên ngay khi có đơn": Tiềm năng → Mới; Có nguy cơ → Đang mua; Ngủ đông, Mất → Đang mua kèm Quay lại (BR-132).
    /// Mới, Đang mua giữ nguyên; Đóng cửa, Lưu trữ không đổi (chỉ đặt tay).
    /// </summary>
    public static (LifecycleStage Stage, bool Comeback) AfterSale(LifecycleStage current) => current switch
    {
        Prospect => (New, false),
        AtRisk => (Active, false),
        Dormant or Lost => (Active, true),
        _ => (current, false),
    };

    /// <summary>BR-136: điểm Ngủ đông thì phiếu đơn tiếp theo (bán hay không bán) phải chọn lý do.</summary>
    public static bool RequiresReason(LifecycleStage current) => current == Dormant;

    /// <summary>BR-137: điểm Tiềm năng ghé đủ ProspectMaxVisits lần không mua, hoặc tạo quá 90 ngày.</summary>
    private static bool SuggestArchive(LifecycleInput i, LifecycleStage target, LifecycleSettings s) =>
        target == Prospect && (i.UnsoldVisitsWhileProspect >= s.ProspectMaxVisits || i.Today.DayNumber - i.CreatedOn.DayNumber > ProspectArchiveDays);
}
