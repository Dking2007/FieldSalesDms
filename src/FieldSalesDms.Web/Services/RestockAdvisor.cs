namespace FieldSalesDms.Web.Services;

/// <summary>Căn cứ của số "Nên nhập thêm".</summary>
public enum RestockBasis { WeeklyPlan, DefaultWeek, NoSalesData }

/// <summary>Gợi ý nhập thêm theo sản phẩm cho tới lần nhận hàng sau (BR-211).</summary>
public sealed record RestockPlan(RestockBasis Basis, DateOnly? NextRestockDate, int DaysToNext, IReadOnlyDictionary<int, int> QtyByProduct)
{
    /// <summary>Câu giải thích hiện cạnh số gợi ý.</summary>
    public string Explanation => Basis switch
    {
        RestockBasis.NoSalesData => "Chưa đủ số bán để gợi ý.",
        RestockBasis.DefaultWeek => $"Chưa có ngày nhận hàng trong kế hoạch tuần, tạm tính cho {RestockAdvisor.DefaultDays} ngày làm việc.",
        _ => $"Tính theo số bán trung bình của anh/chị, đủ đến lần nhận hàng sau ({WeekMath.DayLabel(NextRestockDate!.Value)}).",
    };
}

public static class RestockAdvisor
{
    /// <summary>Một tuần làm việc, dùng khi kế hoạch tuần chưa có ngày Nhận hàng.</summary>
    public const int DefaultDays = 6;

    /// <summary>ceil((bán bình quân × số ngày tới lần nhập sau × 1,1 − đang có) / 10) × 10, không âm.</summary>
    public static int Suggest(decimal avgDaily, int daysToNext, int onHand)
    {
        var need = avgDaily * daysToNext * 1.1m - onHand;
        return need <= 0 ? 0 : (int)(Math.Ceiling(need / 10m) * 10);
    }
}
