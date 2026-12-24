using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>Công thức chấm KPI (BR-112, 113), hàm thuần không đọc CSDL để test số tính tay.</summary>
public static class KpiFormulas
{
    public const decimal Cap = 1.2m;

    /// <summary>min(thực tế / mục tiêu, 1,2) × 100, làm tròn 2 số lẻ. Thiếu số hoặc mục tiêu ≤ 0 thì null (không chấm).</summary>
    public static decimal? Score(decimal? actual, decimal? target) =>
        actual is not { } a || target is not { } t || t <= 0 ? null : Math.Round(Math.Min(a / t, Cap) * 100, 2, MidpointRounding.AwayFromZero);

    /// <summary>Σ(điểm × trọng số) / Σ trọng số của KPI đang bật và có điểm (BR-112, BR-115: KPI chưa chấm được không vào tổng). Không có KPI nào thì null.</summary>
    public static decimal? Total(IEnumerable<(decimal? Score, int Weight, bool Active)> items)
    {
        var used = items.Where(x => x.Active && x.Score is not null && x.Weight > 0).ToList();
        var w = used.Sum(x => x.Weight);
        return w == 0 ? null : Math.Round(used.Sum(x => x.Score!.Value * x.Weight) / w, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>Xếp loại trên số đã làm tròn 2 số lẻ (BR-113): A ≥ t[0], B ≥ t[1], C ≥ t[2], còn lại D.</summary>
    public static string? Grade(decimal? total, int[] thresholds)
    {
        if (total is not { } t) return null;
        t = Math.Round(t, 2, MidpointRounding.AwayFromZero);
        var th = thresholds.Length >= 3 ? thresholds : [90, 75, 60];
        return t >= th[0] ? "A" : t >= th[1] ? "B" : t >= th[2] ? "C" : "D";
    }

    /// <summary>(1 − Σ|đếm − sổ| / Σ sổ) × 100 (K12). Sổ bằng 0: không lệch thì 100, có lệch thì 0.</summary>
    public static decimal StockAccuracy(IEnumerable<(int Book, int Counted)> lines)
    {
        var list = lines.ToList();
        var book = list.Sum(l => l.Book);
        var diff = list.Sum(l => Math.Abs(l.Counted - l.Book));
        if (book == 0) return diff == 0 ? 100 : 0;
        return Math.Max(0, (1 - (decimal)diff / book) * 100);
    }

    /// <summary>Điểm từng nhóm (biểu đồ mạng nhện): tổng có trọng số trong nhóm. Nhóm không có KPI nào chấm được thì null.</summary>
    public static Dictionary<KpiGroup, decimal?> GroupScores(IEnumerable<(KpiGroup Group, decimal? Score, int Weight, bool Active)> items)
    {
        var list = items.ToList();
        return Enum.GetValues<KpiGroup>().ToDictionary(g => g, g => Total(list.Where(x => x.Group == g).Select(x => (x.Score, x.Weight, x.Active))));
    }
}
