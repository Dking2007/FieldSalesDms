namespace FieldSalesDms.Web.Services;

public enum StockLevel { NoSalesData, Low, Normal, High }

/// <summary>Cảnh báo hàng trên tay theo bán bình quân một ngày (BR-27). Chưa có số bán thì không cảnh báo (BR-183).</summary>
public static class StockAlerts
{
    public static StockLevel Classify(int onHand, decimal avgDailySales, int lowDays, int overDays) =>
        avgDailySales <= 0 ? StockLevel.NoSalesData
        : onHand < avgDailySales * lowDays ? StockLevel.Low
        : onHand > avgDailySales * overDays ? StockLevel.High
        : StockLevel.Normal;
}

/// <summary>Một dòng ở màn Hàng trên tay: số đang có, bán bình quân 28 ngày, đủ bán mấy ngày, mức cảnh báo, số nên nhập thêm.</summary>
public sealed record StockStatusRow(int ProductId, string ProductName, int OnHand, decimal AvgDaily28, int? DaysCover, StockLevel Level, int SuggestQty);
