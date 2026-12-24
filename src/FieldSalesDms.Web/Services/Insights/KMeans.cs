namespace FieldSalesDms.Web.Services.Insights;

/// <summary>K-means viết tay (market-intelligence §2.3): khoảng cách Euclid, khởi tạo k-means++ có hạt giống cố định, hoặc từ tâm cụm tháng trước.</summary>
public static class KMeans
{
    /// <summary>Gán từng điểm vào cụm gần nhất rồi dời tâm, tới khi không đổi hoặc hết <paramref name="maxIter"/> vòng. Cụm rỗng giữ tâm cũ.</summary>
    public static int[] Fit(double[][] x, double[][] initialCentroids, int maxIter, out double[][] centroids)
    {
        var k = initialCentroids.Length;
        centroids = initialCentroids.Select(c => (double[])c.Clone()).ToArray();
        var labels = new int[x.Length];
        Array.Fill(labels, -1);
        for (var iter = 0; iter < maxIter; iter++)
        {
            var changed = false;
            for (var i = 0; i < x.Length; i++)
            {
                var best = Nearest(x[i], centroids);
                if (best != labels[i]) { labels[i] = best; changed = true; }
            }
            if (!changed) break;
            var dim = centroids[0].Length;
            var sums = new double[k][];
            var counts = new int[k];
            for (var c = 0; c < k; c++) sums[c] = new double[dim];
            for (var i = 0; i < x.Length; i++)
            {
                counts[labels[i]]++;
                for (var d = 0; d < dim; d++) sums[labels[i]][d] += x[i][d];
            }
            for (var c = 0; c < k; c++)
                if (counts[c] > 0)
                    for (var d = 0; d < dim; d++) centroids[c][d] = sums[c][d] / counts[c];
        }
        return labels;
    }

    /// <summary>
    /// Chạy <paramref name="restarts"/> lần với khởi tạo k-means++ hạt giống seed, seed + 1, …; giữ lần có tổng bình phương khoảng cách nhỏ nhất
    /// (một lần k-means++ có thể rơi vào cực tiểu cục bộ: hai tâm chung một cụm).
    /// </summary>
    public static int[] FitBest(double[][] x, int k, int seed, int restarts, int maxIter, out double[][] centroids)
    {
        (int[] Labels, double[][] C, double Sse) best = ([], [], double.MaxValue);
        for (var r = 0; r < restarts; r++)
        {
            var labels = Fit(x, PlusPlusInit(x, k, seed + r), maxIter, out var c);
            var sse = x.Select((p, i) => Dist2(p, c[labels[i]])).Sum();
            if (sse < best.Sse - 1e-9) best = (labels, c, sse);
        }
        centroids = best.C;
        return best.Labels;
    }

    /// <summary>k-means++: tâm đầu chọn ngẫu nhiên, tâm sau chọn với xác suất tỷ lệ bình phương khoảng cách tới tâm gần nhất.</summary>
    public static double[][] PlusPlusInit(double[][] x, int k, int seed)
    {
        var rnd = new Random(seed);
        var centroids = new List<double[]> { (double[])x[rnd.Next(x.Length)].Clone() };
        var d2 = new double[x.Length];
        while (centroids.Count < k)
        {
            var total = 0.0;
            for (var i = 0; i < x.Length; i++) { d2[i] = Dist2(x[i], centroids[Nearest(x[i], centroids)]); total += d2[i]; }
            if (total <= 0) { centroids.Add((double[])x[rnd.Next(x.Length)].Clone()); continue; }
            var r = rnd.NextDouble() * total;
            var pick = x.Length - 1;
            for (var i = 0; i < x.Length; i++) { r -= d2[i]; if (r <= 0) { pick = i; break; } }
            centroids.Add((double[])x[pick].Clone());
        }
        return [.. centroids];
    }

    public static int Nearest(double[] p, IReadOnlyList<double[]> centroids)
    {
        var (best, bestD) = (0, double.MaxValue);
        for (var c = 0; c < centroids.Count; c++)
        {
            var d = Dist2(p, centroids[c]);
            if (d < bestD) (best, bestD) = (c, d);
        }
        return best;
    }

    public static double Dist2(double[] a, double[] b)
    {
        var s = 0.0;
        for (var i = 0; i < a.Length; i++) { var t = a[i] - b[i]; s += t * t; }
        return s;
    }
}
