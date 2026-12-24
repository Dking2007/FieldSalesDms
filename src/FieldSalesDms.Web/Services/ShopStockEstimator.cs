namespace FieldSalesDms.Web.Services;

/// <summary>Ước hàng còn ở điểm (BR-212). LeftApprox null khi ước đã hết; AskWhy khi quá hai lần chu kỳ chưa lấy (có thể lấy hàng nơi khác).</summary>
public sealed record ShopStockEstimate(int? LeftApprox, bool LikelyOut, bool AskWhy, int CycleDays);

public static class ShopStockEstimator
{
    /// <summary>còn ≈ lần lấy trước − (lần lấy trước ÷ chu kỳ × số ngày từ lần lấy đó).</summary>
    public static ShopStockEstimate Estimate(int lastQty, int cycleDays, int daysSinceVisit)
    {
        var cycle = Math.Max(1, cycleDays);
        var days = Math.Max(0, daysSinceVisit);
        var left = Math.Round(lastQty - lastQty / (double)cycle * days, MidpointRounding.AwayFromZero);
        var askWhy = days > 2 * cycle;
        return new(left > 0 ? (int)left : null, left <= 0 && !askWhy, askWhy, cycle);
    }
}
