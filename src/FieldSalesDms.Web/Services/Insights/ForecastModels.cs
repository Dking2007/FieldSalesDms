namespace FieldSalesDms.Web.Services.Insights;

public sealed record WeekValue(DateOnly WeekStart, double Value);

public sealed record ForecastPoint(DateOnly WeekStart, double Predicted, double Low80, double High80);

/// <summary>Kết quả dự báo: tên mô hình, các tuần tới, độ lệch chuẩn sai số dự báo 1 bước trên lịch sử.</summary>
public sealed record ForecastResult(string Model, IReadOnlyList<ForecastPoint> Points, double ResidualSigma);

/// <summary>
/// Mô hình dự báo theo tuần, viết tay (market-intelligence §2.2, không thư viện học máy). Chọn theo độ dài lịch sử:
/// dưới 8 tuần trung bình 4 tuần, 8–51 tuần Holt, từ 52 tuần Holt-Winters cộng tính mùa 52 tuần có hệ số Tết.
/// Khoảng 80% = ± 1,28 × độ lệch chuẩn sai số dự báo 1 bước, cận dưới không âm (BR-168).
/// </summary>
public static class ForecastModels
{
    public const double Z80 = 1.28;
    public const int Season = 52;
    /// <summary>Hệ số Tết dưới mức này coi là tuần nghỉ bán, không dùng để suy ra mức nền.</summary>
    public const double MinFactor = 0.05;
    public const string Ma4 = "MA4", HoltName = "Holt", HoltWintersName = "HoltWintersTet";
    private static readonly double[] Grid = [0.1, 0.3, 0.5, 0.7, 0.9];

    public static ForecastResult Auto(IReadOnlyList<WeekValue> h, int horizon) => h.Count switch
    {
        < 8 => MovingAverage4(h, horizon),
        < Season => Holt(h, horizon),
        _ => HoltWintersTet(h, horizon),
    };

    public static ForecastResult MovingAverage4(IReadOnlyList<WeekValue> h, int horizon)
    {
        if (h.Count == 0) return new(Ma4, [], 0);
        var y = h.Select(x => x.Value).ToArray();
        var level = y.TakeLast(4).Average();
        var errors = new List<double>();
        for (var t = 1; t < y.Length; t++) errors.Add(y[t] - y[Math.Max(0, t - 4)..t].Average());
        var sigma = errors.Count >= 2 ? Std(errors) : Std(y);
        return Build(Ma4, h, horizon, _ => level, sigma);
    }

    public static ForecastResult Holt(IReadOnlyList<WeekValue> h, int horizon)
    {
        var y = h.Select(x => x.Value).ToArray();
        if (y.Length < 2) return MovingAverage4(h, horizon) with { Model = HoltName };
        var best = (Sse: double.MaxValue, L: 0.0, T: 0.0, Errors: new List<double>());
        foreach (var a in Grid)
            foreach (var b in Grid)
            {
                double l = y[0], tr = y[1] - y[0], sse = 0;
                var errors = new List<double>();
                for (var t = 1; t < y.Length; t++)
                {
                    var e = y[t] - (l + tr);
                    errors.Add(e);
                    sse += e * e;
                    var prev = l;
                    l = a * y[t] + (1 - a) * (l + tr);
                    tr = b * (l - prev) + (1 - b) * tr;
                }
                if (sse < best.Sse) best = (sse, l, tr, errors);
            }
        var (lv, trend) = (best.L, best.T);
        return Build(HoltName, h, horizon, k => lv + k * trend, Std(best.Errors));
    }

    /// <summary>
    /// Holt-Winters cộng tính (m = 52) trên chuỗi đã bỏ ảnh hưởng Tết, rồi đưa Tết trở lại (Review Focus 1 của M7b): Tết dịch theo lịch âm nên mùa 52 tuần
    /// dương lịch không tự đặt được đỉnh Tết đúng tuần. Năm ISO có 53 tuần làm chỉ số mùa trượt 1 tuần mỗi 5–6 năm: chấp nhận được với dữ liệu vài năm.
    /// </summary>
    public static ForecastResult HoltWintersTet(IReadOnlyList<WeekValue> h, int horizon)
    {
        var n = h.Count;
        if (n < Season) return Holt(h, horizon);
        var y = h.Select(x => x.Value).ToArray();
        var f = TetFactors(h);
        double F(DateOnly w) => LunarCalendar.TetWeekOffset(w) is int o && f.TryGetValue(o, out var v) ? v : 1.0;
        var fac = h.Select(x => F(x.WeekStart)).ToArray();
        // Tuần nghỉ Tết gần như không bán (hệ số gần 0): không chia được, coi như giữ mức tuần trước
        var ya = new double[n];
        for (var i = 0; i < n; i++) ya[i] = fac[i] >= MinFactor ? y[i] / fac[i] : i > 0 ? ya[i - 1] : y[i];

        const int m = Season;
        var l0 = ya[..m].Average();
        var t0 = n >= 2 * m ? (ya[m..(2 * m)].Average() - l0) / m : 0;
        var s0 = Enumerable.Range(0, m).Select(i => ya[i] - l0).ToArray();

        var best = (Sse: double.MaxValue, L: 0.0, T: 0.0, S: Array.Empty<double>(), Errors: new List<double>());
        foreach (var a in Grid)
            foreach (var b in Grid)
                foreach (var g in Grid)
                {
                    double l = l0, tr = t0, sse = 0;
                    var s = new double[n + 1];
                    Array.Copy(s0, s, m);
                    var errors = new List<double>();
                    for (var t = m; t < n; t++)
                    {
                        var e = y[t] - (l + tr + s[t - m]) * fac[t]; // sai số 1 bước ở thang gốc
                        errors.Add(e);
                        sse += e * e;
                        var prev = l;
                        l = a * (ya[t] - s[t - m]) + (1 - a) * (l + tr);
                        tr = b * (l - prev) + (1 - b) * tr;
                        s[t] = g * (ya[t] - l) + (1 - g) * s[t - m];
                    }
                    if (sse < best.Sse) best = (sse, l, tr, s, errors);
                }
        var (lv, trend, season) = (best.L, best.T, best.S);
        var last = h[^1].WeekStart;
        return Build(HoltWintersName, h, horizon, k => (lv + k * trend + season[n - m + (k - 1) % m]) * F(last.AddDays(7 * k)),
            best.Errors.Count >= 2 ? Std(best.Errors) : 0);
    }

    /// <summary>
    /// Hệ số Tết f[o], o ∈ [−6, +3]: mỗi năm có Tết trong lịch sử, mức nền L = trung bình các tuần lệch [−14, −7) trước Tết năm đó (cần ít nhất 3 tuần),
    /// f[o] = trung bình qua các năm của y(tuần lệch o) / L. Chưa quan sát thì không có (coi như 1).
    /// </summary>
    public static IReadOnlyDictionary<int, double> TetFactors(IReadOnlyList<WeekValue> h)
    {
        var byWeek = h.ToDictionary(x => x.WeekStart, x => x.Value);
        var sums = new Dictionary<int, (double Sum, int Count)>();
        foreach (var tet in LunarCalendar.All)
        {
            var tw = WeekMath.WeekStartOf(tet);
            var baseWeeks = Enumerable.Range(-14, 7).Select(o => tw.AddDays(7 * o)).Where(byWeek.ContainsKey).Select(w => byWeek[w]).ToList();
            if (baseWeeks.Count < 3) continue;
            var lvl = baseWeeks.Average();
            if (lvl <= 0) continue;
            for (var o = LunarCalendar.MinOffset; o <= LunarCalendar.MaxOffset; o++)
                if (byWeek.TryGetValue(tw.AddDays(7 * o), out var v))
                {
                    var (sum, count) = sums.GetValueOrDefault(o);
                    sums[o] = (sum + v / lvl, count + 1);
                }
        }
        return sums.ToDictionary(x => x.Key, x => x.Value.Sum / x.Value.Count);
    }

    private static ForecastResult Build(string model, IReadOnlyList<WeekValue> h, int horizon, Func<int, double> predict, double sigma)
    {
        var last = h.Count == 0 ? DateOnly.MinValue : h[^1].WeekStart;
        var band = Z80 * sigma;
        var points = Enumerable.Range(1, horizon).Select(k =>
        {
            var p = Math.Max(0, predict(k));
            return new ForecastPoint(last.AddDays(7 * k), p, Math.Max(0, p - band), p + band);
        }).ToList();
        return new(model, points, sigma);
    }

    private static double Std(IReadOnlyCollection<double> v)
    {
        if (v.Count == 0) return 0;
        var mean = v.Average();
        return Math.Sqrt(v.Sum(x => (x - mean) * (x - mean)) / v.Count);
    }
}
