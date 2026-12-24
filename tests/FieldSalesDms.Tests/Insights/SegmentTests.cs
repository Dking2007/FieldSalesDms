using FieldSalesDms.Tests.M4;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using FieldSalesDms.Web.Services.Insights;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Tests.Insights;

/// <summary>Phân nhóm điểm bán bằng k-means (M7b Task 5, market-intelligence §2.3, BR-183).</summary>
[Collection(nameof(AppCollection))]
public class SegmentTests(AppFixture app)
{
    private static double Gauss(Random r) => Math.Sqrt(-2 * Math.Log(1 - r.NextDouble())) * Math.Cos(2 * Math.PI * r.NextDouble());

    [Fact]
    public void MI_kmeans_separates_five_synthetic_groups()
    {
        var rnd = new Random(3);
        double[][] centers = [[0, 0, 0], [10, 0, 0], [0, 10, 0], [0, 0, 10], [10, 10, 10]];
        var x = new List<double[]>();
        var truth = new List<int>();
        for (var i = 0; i < 500; i++)
        {
            var c = i % 5;
            x.Add(centers[c].Select(v => v + Gauss(rnd)).ToArray());
            truth.Add(c);
        }
        var labels = KMeans.FitBest([.. x], 5, 42, 10, 100, out _);
        // Độ thuần: mỗi cụm lấy nhãn thật nhiều nhất
        var pure = labels.Select((l, i) => (l, t: truth[i])).GroupBy(p => p.l).Sum(g => g.GroupBy(p => p.t).Max(h => h.Count()));
        Assert.True(pure >= 475, $"độ thuần {pure}/500");
    }

    /// <summary>Năm nhóm đặc trưng rõ: lớn đều, ưa sản phẩm mới, thất thường, điểm mới, nhỏ thưa.</summary>
    private static List<OutletFeatures> Synthetic(Random rnd, int perGroup = 40)
    {
        var list = new List<OutletFeatures>();
        var id = 0;
        double J(double v, double s = 0.05) => Math.Max(0, v * (1 + s * Gauss(rnd)));
        for (var i = 0; i < perGroup; i++)
        {
            list.Add(new(++id, J(400), J(6), J(0.1), 3, J(0.05), 0.95, OutletType.Wholesaler2, false, 14));   // lớn, đều
            list.Add(new(++id, J(60), J(12), J(0.2), 2, J(0.6), 0.8, OutletType.Grocery, false, 7));         // ưa sản phẩm mới
            list.Add(new(++id, J(80), J(20), J(1.5), 1, J(0.05), 0.5, OutletType.Grocery, false, 4));        // thất thường
            list.Add(new(++id, J(50), J(10), J(0.3), 1, J(0.05), 0.8, OutletType.Store, true, 5));           // điểm mới
            list.Add(new(++id, J(20), J(25), J(0.2), 1, J(0.02), 0.6, OutletType.Grocery, false, 3));        // nhỏ, thưa
        }
        return list;
    }

    [Fact]
    public void MI_first_run_naming_rules()
    {
        var f = Synthetic(new Random(5));
        var (labels, _) = SegmentModel.Run(SegmentModel.Normalize(f.Select(SegmentModel.Raw).ToList()), null);
        int Major(int group) => labels.Where((_, i) => i % 5 == group).GroupBy(l => l).MaxBy(g => g.Count())!.Key;
        Assert.Equal(SegmentModel.Large, Major(0));
        Assert.Equal(SegmentModel.LovesNew, Major(1));
        Assert.Equal(SegmentModel.Irregular, Major(2));
        Assert.Equal(SegmentModel.NewGrowing, Major(3));
        Assert.Equal(SegmentModel.SmallSparse, Major(4));
        Assert.Equal("Đại lý lớn, lấy đều", SegmentModel.Groups[Major(0)].Name);
    }

    [Fact]
    public void MI_segment_names_stable_when_data_changes_little()
    {
        var rnd = new Random(9);
        var sep = Synthetic(rnd);
        var (l1, c1) = SegmentModel.Run(SegmentModel.Normalize(sep.Select(SegmentModel.Raw).ToList()), null);
        // Tháng sau: 2% số điểm đổi số liệu chút ít
        var oct = sep.Select((f, i) => i % 50 == 0 ? f with { MonthlyQty = f.MonthlyQty * 1.1, QtyCv = f.QtyCv * 1.2 } : f).ToList();
        var (l2, _) = SegmentModel.Run(SegmentModel.Normalize(oct.Select(SegmentModel.Raw).ToList()), c1);
        var same = l1.Zip(l2).Count(p => p.First == p.Second);
        Assert.True(same >= 0.95 * l1.Length, $"{same}/{l1.Length} giữ nhóm");
    }

    [Fact]
    public async Task MI_segment_run_idempotent_and_needs_enough_outlets()
    {
        var rep = await app.NewRepAsync();
        var p = (await app.NewProductAsync()).Id;
        var outlets = new List<int>();
        for (var i = 0; i < SegmentService.MinOutlets + 2; i++)
        {
            var o = await app.OutletAsync(rep.Id, i % 3 == 0 ? OutletType.Wholesaler2 : OutletType.Grocery);
            outlets.Add(o);
            for (var k = 0; k <= i % 4; k++) await app.SellAsync(rep.Id, o, new DateOnly(2036, 3, 2 + 7 * k), (p, 5 + i * (k + 1)));
        }

        var n1 = await app.Svc<SegmentService, int>(s => s.RunMonthlyAsync(2036, 3));
        var n2 = await app.Svc<SegmentService, int>(s => s.RunMonthlyAsync(2036, 3));
        Assert.Equal(outlets.Count, n1);
        Assert.Equal(n1, n2);
        Assert.Equal(outlets.Count, await app.Db(db => db.OutletSegments.CountAsync(x => x.Year == 2036 && x.Month == 3)));

        // Tháng 8/2036: không điểm nào mua trong 90 ngày → chưa đủ để chia
        Assert.Equal(0, await app.Svc<SegmentService, int>(s => s.RunMonthlyAsync(2036, 8)));
        var view = await app.Svc<SegmentService, SegmentView>(s => s.GetAsync(UserScope.System));
        Assert.NotNull(view.Year);
    }
}
