namespace FieldSalesDms.Web.Services;

/// <summary>Ngày Nhận hàng kế tiếp trong kế hoạch tuần của chuyên viên (BR-10, BR-211). Bản thật là PlanService.</summary>
public interface IRestockScheduleSource
{
    /// <summary>Ngày đánh dấu Nhận hàng đầu tiên sau ngày after (không tính after), hoặc null nếu chưa có.</summary>
    Task<DateOnly?> NextRestockDateAsync(Guid repId, DateOnly after);
}
