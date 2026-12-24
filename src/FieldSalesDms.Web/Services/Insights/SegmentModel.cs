using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services.Insights;

/// <summary>Đặc trưng mua hàng của một điểm trong 90 ngày tới hết tháng (market-intelligence §2.3).</summary>
public sealed record OutletFeatures(int OutletId, double MonthlyQty, double CycleDays, double QtyCv, int ProductCount, double NewProductShare, double SuccessRate,
    OutletType Type, bool IsNewOutlet, int SaleDays);

/// <summary>
/// Phân nhóm điểm bán, phần thuần (không CSDL): chuẩn hóa min–max 0–1, k-means k = 5; có tâm tháng trước thì khởi tạo bằng tâm đó (tên nhóm giữ nguyên),
/// lần đầu k-means++ hạt giống 42 (10 lần, giữ lần tốt nhất) rồi đặt tên theo đặc trưng nổi bật.
/// </summary>
public static class SegmentModel
{
    public const int K = 5, Seed = 42, Restarts = 10, MaxIter = 100;
    public const int Large = 0, SmallSparse = 1, LovesNew = 2, Irregular = 3, NewGrowing = 4;

    /// <summary>Tên và đặc điểm theo thứ tự cố định (chỉ số = thứ tự nhóm).</summary>
    public static readonly (string Name, string Description)[] Groups =
    [
        ("Đại lý lớn, lấy đều", "Lấy nhiều, đều đặn, nhiều mặt hàng"),
        ("Tạp hóa nhỏ, lấy thưa", "Mỗi lần lấy ít, ít mặt hàng"),
        ("Điểm ưa sản phẩm mới", "Thử sản phẩm mới sớm, hay mua lại"),
        ("Điểm thất thường", "Lúc lấy nhiều, lúc bỏ vài tuần"),
        ("Điểm mới đang tăng", "Mở dưới 90 ngày, lượng lấy tăng dần"),
    ];

    // Cột của vectơ đặc trưng
    private const int ColQty = 0, ColCv = 2, ColNew = 4, ColNewOutlet = 6;

    public static double[] Raw(OutletFeatures f) =>
    [
        Math.Log(1 + f.MonthlyQty), f.CycleDays, f.QtyCv, f.ProductCount, f.NewProductShare, f.SuccessRate, f.IsNewOutlet ? 1 : 0,
        f.Type == OutletType.Wholesaler2 ? 1 : 0, f.Type == OutletType.Grocery ? 1 : 0, f.Type == OutletType.Store ? 1 : 0,
    ];

    /// <summary>Chuẩn hóa từng cột về 0–1 (cột không đổi thì 0).</summary>
    public static double[][] Normalize(IReadOnlyList<double[]> raw)
    {
        if (raw.Count == 0) return [];
        var dim = raw[0].Length;
        var (min, max) = (new double[dim], new double[dim]);
        for (var d = 0; d < dim; d++) { min[d] = raw.Min(r => r[d]); max[d] = raw.Max(r => r[d]); }
        return raw.Select(r => Enumerable.Range(0, dim).Select(d => max[d] > min[d] ? (r[d] - min[d]) / (max[d] - min[d]) : 0).ToArray()).ToArray();
    }

    /// <summary>
    /// Gán nhóm. <paramref name="previous"/> (tâm tháng trước theo thứ tự nhóm, đủ K tâm cùng số chiều) thì khởi tạo bằng đó và nhãn chính là thứ tự nhóm;
    /// không có thì k-means++ rồi đặt tên. Trả nhãn (thứ tự nhóm) và tâm theo thứ tự nhóm.
    /// </summary>
    public static (int[] Labels, double[][] Centroids) Run(double[][] x, double[][]? previous)
    {
        var dim = x[0].Length;
        if (previous is { Length: K } && previous.All(c => c.Length == dim))
            return (KMeans.Fit(x, previous, MaxIter, out var kept), kept);
        var labels = KMeans.FitBest(x, K, Seed, Restarts, MaxIter, out var centroids);
        var names = NameClusters(centroids);
        var ordered = new double[K][];
        for (var c = 0; c < K; c++) ordered[names[c]] = centroids[c];
        return (labels.Select(l => names[l]).ToArray(), ordered);
    }

    /// <summary>
    /// Đặt tên lần đầu, lần lượt: sản lượng cao và đều nhất → "Đại lý lớn, lấy đều"; tỷ trọng sản phẩm mới cao nhất → "Điểm ưa sản phẩm mới";
    /// biến thiên cao nhất → "Điểm thất thường"; tỷ trọng điểm mới mua lần đầu trong 90 ngày cao nhất → "Điểm mới đang tăng"; còn lại → "Tạp hóa nhỏ, lấy thưa".
    /// Trả thứ tự nhóm cho từng cụm.
    /// </summary>
    public static int[] NameClusters(double[][] centroids)
    {
        var result = new int[centroids.Length];
        var left = Enumerable.Range(0, centroids.Length).ToList();
        void Take(int group, Func<double[], double> score)
        {
            var c = left.MaxBy(i => score(centroids[i]));
            result[c] = group;
            left.Remove(c);
        }
        Take(Large, c => c[ColQty] - c[ColCv]);
        Take(LovesNew, c => c[ColNew]);
        Take(Irregular, c => c[ColCv]);
        Take(NewGrowing, c => c[ColNewOutlet]);
        foreach (var c in left) result[c] = SmallSparse;
        return result;
    }
}
