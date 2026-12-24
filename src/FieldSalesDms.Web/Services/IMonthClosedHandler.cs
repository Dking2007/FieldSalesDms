namespace FieldSalesDms.Web.Services;

/// <summary>
/// Việc phải làm khi một tháng chốt sổ hoặc mở lại (BR-75, BR-76). Chạy trong cùng giao dịch với lần chốt / mở, theo Order tăng dần;
/// handler ném lỗi thì hủy cả lần chốt / mở. M7: KpiMonthClosedHandler (BR-116). M6b: tồn đầu phiên, đóng phiên. M7b: đánh dấu gói lưu trữ cũ khi mở sổ.
/// </summary>
public interface IMonthClosedHandler
{
    int Order { get; }
    Task OnClosedAsync(int year, int month, CancellationToken ct);
    Task OnReopenedAsync(int year, int month, CancellationToken ct);
}

/// <summary>Chốt sổ thì chốt KPI tháng (tính lần cuối với mốc cuối tháng); mở sổ thì bỏ chốt để lần tính sau ghi đè (BR-116).</summary>
public sealed class KpiMonthClosedHandler(KpiService kpi) : IMonthClosedHandler
{
    public int Order => 100;
    public Task OnClosedAsync(int year, int month, CancellationToken ct) => kpi.FinalizeMonthAsync(year, month, ct);
    public Task OnReopenedAsync(int year, int month, CancellationToken ct) => kpi.UnfinalizeMonthAsync(year, month, ct);
}
