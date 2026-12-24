using FieldSalesDms.Web.Domain;
using static FieldSalesDms.Web.Domain.LifecycleStage;

namespace FieldSalesDms.Web.Services.Lifecycle;

/// <summary>
/// Một điểm có thể gợi ý ghé. LastVisit: ngày nghiệp vụ lần ghé gần nhất. Gợi ý chữ (không bắt buộc) để chọn việc nên làm (lifecycle.md §1.4 bước 8):
/// UsualHint "Sản phẩm B 30 bao, Sản phẩm A 20 bao" (số lượng quen), DroppedProduct tên sản phẩm điểm vừa bỏ, NewProduct tên sản phẩm MỚI điểm chưa lấy.
/// </summary>
public sealed record SuggestionCandidate(int OutletId, string Name, LifecycleStage Stage, OutletTier Tier, decimal Revenue90d,
    DateOnly? LastVisit, DateOnly? NextExpectedSale, Regularity? Regularity, int UnsoldVisitCount, int CommuneId,
    string? UsualHint = null, string? DroppedProduct = null, string? NewProduct = null);

/// <summary>Nhóm gợi ý theo thứ tự BR-134. Số càng nhỏ càng ưu tiên.</summary>
public enum SuggestionReason { AtRisk = 1, DueToBuy = 2, DueByTier = 3, NewlyActive = 4, Prospect = 5 }

/// <summary>ActionText là chữ tiếng Việt hiện cho chuyên viên. DaysLate: số ngày đã quá hạn ghé theo hạng hoặc quá ngày dự kiến mua (không âm).</summary>
public sealed record VisitSuggestion(int OutletId, string Name, SuggestionReason Reason, string ActionText, int DaysLate);

/// <summary>
/// Gợi ý ghé (BR-134; lifecycle.md §1.2, §1.4 bước 8). Hàm thuần. Thứ tự: Có nguy cơ → Đến hạn mua (hôm nay ≥ ngày dự kiến − 2) →
/// đến hạn ghé theo hạng → Mới kích hoạt → Tiềm năng; trong nhóm doanh thu 90 ngày lớn trước, rồi lâu chưa ghé trước. Không gợi ý Mất, Đóng cửa, Lưu trữ.
/// Ngủ đông theo đúng BR-134 vào nhóm "đến hạn ghé theo hạng" (câu hỏi mở 8), việc nên làm là hỏi lý do.
/// Không có kiểm tra sức tải tuần: đã bỏ theo BR-135, BR-220.
/// </summary>
public static class VisitSuggestionRanker
{
    public const int DueToBuyLeadDays = 2;
    public const int NewlyActiveDays = 7;

    /// <summary>byTier: [Kim cương, Vàng, Bạc, Đồng, Tiềm năng]. Chưa có hạng thì như Đồng (câu hỏi mở 10).</summary>
    public static int FrequencyDays(LifecycleStage st, OutletTier tier, IReadOnlyList<int> byTier)
    {
        if (st == Prospect) return byTier[4];
        return tier switch
        {
            OutletTier.Diamond => byTier[0],
            OutletTier.Gold => byTier[1],
            OutletTier.Silver => byTier[2],
            _ => byTier[3],
        };
    }

    public static IReadOnlyList<VisitSuggestion> Rank(IEnumerable<SuggestionCandidate> candidates, DateOnly today, LifecycleSettings s)
    {
        var list = new List<(SuggestionCandidate C, SuggestionReason R, int Since)>();
        foreach (var c in candidates)
        {
            var since = DaysSince(c.LastVisit, today);
            if (Group(c, today, since, s) is { } r) list.Add((c, r, since));
        }
        return list.OrderBy(x => x.R).ThenByDescending(x => x.C.Revenue90d).ThenByDescending(x => x.Since).ThenBy(x => x.C.OutletId)
            .Select(x => new VisitSuggestion(x.C.OutletId, x.C.Name, x.R, ActionText(x.C, x.R), DaysLate(x.C, x.R, x.Since, today, s)))
            .ToList();
    }

    private static int DaysSince(DateOnly? last, DateOnly today) => last is { } d ? today.DayNumber - d.DayNumber : int.MaxValue;

    private static SuggestionReason? Group(SuggestionCandidate o, DateOnly today, int since, LifecycleSettings s) => o.Stage switch
    {
        Lost or Closed or Archived => null,
        AtRisk => SuggestionReason.AtRisk,
        _ when o.Regularity != Regularity.Random && o.NextExpectedSale is { } n && today >= n.AddDays(-DueToBuyLeadDays) => SuggestionReason.DueToBuy,
        Prospect => o.UnsoldVisitCount < s.ProspectMaxVisits && since >= FrequencyDays(o.Stage, o.Tier, s.VisitFrequencyByTier) ? SuggestionReason.Prospect : null,
        _ when since >= FrequencyDays(o.Stage, o.Tier, s.VisitFrequencyByTier) => SuggestionReason.DueByTier,
        New when since >= NewlyActiveDays => SuggestionReason.NewlyActive,
        _ => null,
    };

    /// <summary>Việc nên làm (lifecycle.md §1.4 bước 8): hỏi lý do → đến hạn lấy hàng → hỏi vì sao bỏ sản phẩm → giới thiệu sản phẩm mới → ghé theo lịch.</summary>
    public static string ActionText(SuggestionCandidate o, SuggestionReason r)
    {
        if (o.Stage is AtRisk or Dormant) return "Ghé hỏi lý do";
        if (r == SuggestionReason.DueToBuy) return o.UsualHint is { Length: > 0 } u ? $"Đến hạn lấy hàng · gợi ý: {u}" : "Đến hạn lấy hàng";
        if (o.DroppedProduct is { Length: > 0 } d) return $"Hỏi vì sao ngừng lấy {d}";
        if (o.NewProduct is { Length: > 0 } p) return $"Giới thiệu {p}";
        return r == SuggestionReason.Prospect ? "Ghé chào hàng" : "Ghé theo lịch";
    }

    private static int DaysLate(SuggestionCandidate o, SuggestionReason r, int since, DateOnly today, LifecycleSettings s) => r switch
    {
        SuggestionReason.DueToBuy when o.NextExpectedSale is { } n => Math.Max(0, today.DayNumber - n.DayNumber),
        SuggestionReason.DueByTier when since != int.MaxValue => Math.Max(0, since - FrequencyDays(o.Stage, o.Tier, s.VisitFrequencyByTier)),
        _ => 0,
    };
}
