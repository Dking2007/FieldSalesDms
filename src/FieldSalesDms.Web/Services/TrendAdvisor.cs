using System.Globalization;

namespace FieldSalesDms.Web.Services;

/// <summary>Một phương án gợi ý trên màn Diễn biến: tiêu đề nêu khu vực và sản phẩm, đúng 2 con số làm chứng, số bao ước thêm mỗi tuần kèm cách tính.</summary>
public sealed record TrendOption(string Id, string Title, IReadOnlyList<(string Label, string Value)> Evidence, int Gain, string How, string? GoKey);

/// <summary>Một chuyên viên × sản phẩm trong nơi đang xem: số bao tuần đầu, tuần cuối khoảng; số điểm mua hai tuần đó; hàng trên tay và bán bình quân một ngày (BR-27).</summary>
public sealed record AdvisorCell(string RepKey, string Area, int ProductId, string Product, int Q0, int Q1, int Buyers0, int Buyers1, int OnHand, decimal DailySales)
{
    public int Delta => Q1 - Q0;
    public decimal? Cover => DailySales > 0 ? Math.Max(0, OnHand) / DailySales : null;
}

/// <summary>Một chuyên viên: số bao, số điểm mua tuần cuối; của cả phân hiệu để so sánh. IsNew: chuyên viên mới, không so số bao mỗi điểm.</summary>
public sealed record AdvisorRep(string RepKey, string Area, bool IsNew, int Qty, int Buyers, int BranchQty, int BranchBuyers);

/// <summary>Tỷ trọng sản phẩm mới ở nơi đang xem so với cả phạm vi. Place: tên nơi; RefName: tên phạm vi so sánh (Toàn phòng…).</summary>
public sealed record AdvisorShare(string Key, string Place, int ProductId, string Product, int ProductLast, int TotalLast, decimal RefShare, string RefName, int? OutletsWith, int? OutletsAll)
{
    public decimal Share => TotalLast == 0 ? 0 : (decimal)ProductLast / TotalLast;
}

/// <summary>
/// Phương án gợi ý của màn Diễn biến (BR-218): tối đa 3, theo đúng nơi và sản phẩm đang xem, mỗi phương án 2 con số làm chứng (BR-197).
/// Nêu theo khu vực và sản phẩm, không bao giờ nêu tên người (BR-219); không có khuyến mại (BR-169). Hàm thuần để test cố định.
/// Nguồn: chỗ giảm nhiều nhất (còn dưới 3 ngày hàng → nhập thêm; đủ hàng → ghé lại các điểm đã bớt lấy; ước lấy lại một nửa); tỷ trọng sản phẩm mới thấp hơn
/// cả phạm vi (ước đạt bằng); số bao mỗi điểm thấp hơn cả phân hiệu (ước thu hẹp 30%); hàng trên tay dưới 4 ngày (ước số bao hụt nếu không đủ 5 ngày bán).
/// </summary>
public static class TrendAdvisor
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");
    public const int MaxOptions = 3, DropThreshold = 20;

    private static string N(decimal v) => v.ToString("#,##0", Vi);
    private static string D1(decimal v) => v.ToString("0.#", Vi);
    private static string Pct(decimal v) => (v * 100).ToString("0.#", Vi) + "%";

    /// <summary>Làm tròn tới chục, ít nhất 10 bao.</summary>
    public static int Tens(decimal v) => Math.Max(10, (int)Math.Round(v / 10, MidpointRounding.AwayFromZero) * 10);

    public static IReadOnlyList<TrendOption> Options(IReadOnlyList<AdvisorCell> cells, IReadOnlyList<AdvisorRep> reps, AdvisorShare? newProduct, int? productFilter)
    {
        var list = new List<TrendOption>();
        var scoped = cells.Where(c => productFilter is null || c.ProductId == productFilter).ToList();
        var worst = scoped.OrderBy(c => c.Delta).FirstOrDefault();
        if (worst is { Delta: < -DropThreshold })
        {
            var low = worst.Cover is < 3;
            list.Add(new($"a-{worst.RepKey}-{worst.ProductId}",
                low ? $"Nhập thêm {worst.Product} cho {worst.Area}" : $"Ghé lại các điểm đã bớt lấy {worst.Product} ở {worst.Area}",
                [($"{worst.Product} mỗi tuần", $"{N(worst.Q0)} → {N(worst.Q1)} bao"),
                 low ? ("Còn trên tay", $"{N(worst.OnHand)} bao, đủ {D1(worst.Cover!.Value)} ngày") : ("Điểm có mua mỗi tuần", $"{N(worst.Buyers0)} → {N(worst.Buyers1)}")],
                Tens(-worst.Delta / 2m), "Tạm tính lấy lại một nửa phần đã mất", $"{worst.RepKey}|{worst.ProductId}"));
        }

        if (newProduct is { TotalLast: > 0 } np && (productFilter is null || productFilter == np.ProductId) && np.Share < np.RefShare * 0.97m)
        {
            (string, string) second = np.OutletsWith is { } w && np.OutletsAll is { } all
                ? ($"Điểm đã mua {np.Product}", $"{N(w)} / {N(all)}")
                : ($"{np.Product} mỗi tuần", $"{N(np.ProductLast)} bao");
            list.Add(new($"w-{np.Key}", $"Đưa {np.Product} vào thêm điểm ở {np.Place}",
                [($"Tỷ trọng {np.Product}", $"{Pct(np.Share)}, {np.RefName.ToLower(Vi)} {Pct(np.RefShare)}"), second],
                Tens((np.RefShare - np.Share) * np.TotalLast), $"Tạm tính đạt tỷ trọng bằng {np.RefName.ToLower(Vi)}", $"{np.Key}|{np.ProductId}"));
        }

        if (productFilter is null)
        {
            var weak = reps.Where(r => !r.IsNew && r.Buyers > 0 && r.BranchBuyers > 0 && (reps.Count == 1 || worst is null || worst.Delta >= -DropThreshold || r.RepKey != worst.RepKey))
                .Select(r => (r, v: (decimal)r.Qty / r.Buyers, u: (decimal)r.BranchQty / r.BranchBuyers))
                .Where(x => x.u > 0).OrderBy(x => x.v / x.u).FirstOrDefault();
            if (weak.r is not null && weak.v < weak.u * 0.95m)
                list.Add(new($"k-{weak.r.RepKey}", $"Tăng số bao mỗi điểm ở {weak.r.Area}",
                    [("Mỗi điểm lấy", $"{N(Math.Round(weak.v))} bao, cả phân hiệu {N(Math.Round(weak.u))}"), ("Điểm có mua mỗi tuần", N(weak.r.Buyers))],
                    Tens((weak.u - weak.v) * 0.3m * weak.r.Buyers), "Tạm tính thu hẹp 30% khoảng cách với cả phân hiệu", weak.r.RepKey));
        }

        if (list.Count < MaxOptions)
        {
            var thin = scoped.Where(c => c.Cover is < 4 && !list.Any(o => o.Id == $"a-{c.RepKey}-{c.ProductId}"))
                .OrderByDescending(c => (5 - c.Cover!.Value) * c.DailySales).FirstOrDefault();
            if (thin is not null)
                list.Add(new($"h-{thin.RepKey}-{thin.ProductId}", $"Giữ đủ {thin.Product} cho {thin.Area}",
                    [("Còn trên tay", $"{N(thin.OnHand)} bao, đủ {D1(thin.Cover!.Value)} ngày"), ("Bán mỗi ngày", $"{N(Math.Round(thin.DailySales))} bao")],
                    Tens((5 - thin.Cover!.Value) * thin.DailySales), "Số bao có thể hụt nếu không nhập đủ 5 ngày bán", $"{thin.RepKey}|{thin.ProductId}"));
        }
        return list.Take(MaxOptions).ToList();
    }

    /// <summary>
    /// Dự kiến 4 tuần nếu giữ nhịp 6 tuần qua (BR-218): độ dốc bình phương nhỏ nhất của 6 tuần cuối, giảm dần 25% mỗi tuần, không âm.
    /// Vùng lệch (BR-168) = dự kiến × sai số khớp 6 tuần (MAPE, ít nhất 5%) × căn bậc hai số tuần tới; sai số quá 30% là "kém tin cậy". Chỉ để tham khảo, không thành mức phải đạt (BR-114).
    /// </summary>
    public static TrendForecast? Forecast(IReadOnlyList<int> series)
    {
        if (series.Count < 6) return null;
        var y = series.Skip(series.Count - 6).Select(v => (decimal)v).ToArray();
        if (y.All(v => v == 0)) return null;
        var my = y.Average();
        var slope = y.Select((v, i) => (i - 2.5m) * (v - my)).Sum() / 17.5m;
        var fit = Enumerable.Range(0, 6).Select(i => my + slope * (i - 2.5m)).ToArray();
        var errs = y.Select((v, i) => (v, f: fit[i])).Where(x => x.v > 0).Select(x => Math.Abs(x.f - x.v) / x.v).ToList();
        var mape = errs.Count == 0 ? 1m : errs.Average();
        var width = Math.Max(0.05m, mape);
        decimal v0 = series[^1], k = slope;
        var values = new List<decimal>(); var lo = new List<decimal>(); var hi = new List<decimal>();
        for (var i = 1; i <= 4; i++)
        {
            k *= 0.75m;
            v0 = Math.Max(0, v0 + k);
            var half = v0 * width * (decimal)Math.Sqrt(i);
            values.Add(Math.Round(v0, 1)); lo.Add(Math.Round(Math.Max(0, v0 - half), 1)); hi.Add(Math.Round(v0 + half, 1));
        }
        return new(values, lo, hi, Math.Round(mape, 3), mape > 0.30m);
    }
}

/// <summary>Đường dự kiến 4 tuần tới, vùng lệch thấp/cao, sai số khớp 6 tuần qua (MAPE), có kém tin cậy không (BR-168).</summary>
public sealed record TrendForecast(IReadOnlyList<decimal> Values, IReadOnlyList<decimal> Low, IReadOnlyList<decimal> High, decimal Mape, bool Unreliable);
