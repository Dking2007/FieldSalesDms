namespace FieldSalesDms.Web.Services;

/// <summary>Số bao tháng này tính đến asOf (gồm cả hôm nay) và tháng trước đến cùng ngày.</summary>
public sealed record MonthSoFar(DateOnly AsOf, int Quantity, int PrevMonthQuantity);

public partial class ReportService
{
    /// <summary>
    /// Dải "Tháng này đã bán" ở Hôm nay và Tôi (F2, F11): cùng nguồn số với Kết quả của tôi (<see cref="RepResultAsync"/>, BR-118, BR-222),
    /// chỉ của chính chuyên viên, không có chỉ tiêu (BR-114).
    /// </summary>
    public async Task<MonthSoFar> RepMonthSoFarAsync(UserScope s, DateOnly asOf)
    {
        if (!s.IsRep) throw new ForbiddenException("Màn này chỉ dành cho chuyên viên bán hàng.");
        var month = new DateOnly(asOf.Year, asOf.Month, 1);
        var pm = month.AddMonths(-1);
        var cur = await TotalsAsync(s, month, asOf, null, s.UserId);
        var prev = await TotalsAsync(s, pm, SameDayIn(pm, asOf.Day), null, s.UserId);
        return new(asOf, cur.Quantity, prev.Quantity);
    }
}
