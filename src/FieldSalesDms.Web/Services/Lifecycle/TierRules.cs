using System.Globalization;
using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services.Lifecycle;

/// <summary>Hạng điểm bán theo doanh thu 90 ngày (BR-101). Hàm thuần.</summary>
public static class TierRules
{
    /// <summary>
    /// "a,b,c,d" là ngưỡng Đồng, Bạc, Vàng, Kim cương, tăng dần. Dấu chấm, khoảng trắng trong số là phân cách nghìn ("5.000.000").
    /// Rỗng, không đủ 4 số, không đọc được hoặc không tăng dần → null (chưa đặt ngưỡng: mọi điểm chưa có hạng, BR-183).
    /// </summary>
    public static IReadOnlyList<decimal>? ParseThresholds(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var parts = raw.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != 4) return null;
        var values = new List<decimal>(4);
        foreach (var p in parts)
        {
            var digits = p.Replace(".", "").Replace(" ", "").Replace(" ", "");
            if (!decimal.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var v)) return null;
            values.Add(v);
        }
        for (var i = 1; i < values.Count; i++) if (values[i] <= values[i - 1]) return null;
        return values;
    }

    public static OutletTier Classify(decimal revenue90d, IReadOnlyList<decimal>? thresholds)
    {
        if (thresholds is not { Count: 4 } t) return OutletTier.None;
        return revenue90d >= t[3] ? OutletTier.Diamond
            : revenue90d >= t[2] ? OutletTier.Gold
            : revenue90d >= t[1] ? OutletTier.Silver
            : revenue90d >= t[0] ? OutletTier.Bronze
            : OutletTier.None;
    }
}
