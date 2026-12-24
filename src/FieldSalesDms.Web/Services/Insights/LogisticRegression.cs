namespace FieldSalesDms.Web.Services.Insights;

/// <summary>
/// Hồi quy logistic viết tay (market-intelligence §2.4): chuẩn hóa z-score bên trong, gradient descent theo lô, phạt L2.
/// <see cref="Explain"/> trả đóng góp w_i × z_i của từng đặc trưng, lớn nhất trước, để nêu 3 lý do.
/// </summary>
public sealed class LogisticRegression
{
    private double[] _w = [], _mean = [], _std = [];
    private double _b;

    public IReadOnlyList<double> Weights => _w;

    /// <summary>Mô hình có sẵn trọng số (đặc trưng đã chuẩn hóa: trung bình 0, độ lệch 1).</summary>
    public static LogisticRegression FromWeights(double[] w, double bias = 0) =>
        new() { _w = (double[])w.Clone(), _b = bias, _mean = new double[w.Length], _std = Enumerable.Repeat(1.0, w.Length).ToArray() };

    public void Fit(double[][] x, int[] y, double lr = 0.1, int epochs = 500, double l2 = 0.01)
    {
        var (n, dim) = (x.Length, x[0].Length);
        _mean = new double[dim];
        _std = new double[dim];
        for (var d = 0; d < dim; d++)
        {
            _mean[d] = x.Average(r => r[d]);
            var v = x.Average(r => (r[d] - _mean[d]) * (r[d] - _mean[d]));
            _std[d] = v > 1e-12 ? Math.Sqrt(v) : 1;
        }
        var z = x.Select(Z).ToArray();
        _w = new double[dim];
        _b = 0;
        for (var e = 0; e < epochs; e++)
        {
            var gw = new double[dim];
            var gb = 0.0;
            for (var i = 0; i < n; i++)
            {
                var err = Sigmoid(Dot(z[i]) + _b) - y[i];
                for (var d = 0; d < dim; d++) gw[d] += err * z[i][d];
                gb += err;
            }
            for (var d = 0; d < dim; d++) _w[d] -= lr * (gw[d] / n + l2 * _w[d]);
            _b -= lr * gb / n;
        }
    }

    public double Predict(double[] x) => Sigmoid(Dot(Z(x)) + _b);

    /// <summary>Đóng góp w_i × z_i giảm dần (dương là đẩy về phía thôi mua).</summary>
    public IReadOnlyList<(int Feature, double Contribution)> Explain(double[] x)
    {
        var z = Z(x);
        return z.Select((v, i) => (i, _w[i] * v)).OrderByDescending(t => t.Item2).ToList();
    }

    private double[] Z(double[] x) => x.Select((v, d) => (v - _mean[d]) / _std[d]).ToArray();
    private double Dot(double[] z) { var s = 0.0; for (var d = 0; d < z.Length; d++) s += _w[d] * z[d]; return s; }
    private static double Sigmoid(double t) => 1 / (1 + Math.Exp(-t));
}
