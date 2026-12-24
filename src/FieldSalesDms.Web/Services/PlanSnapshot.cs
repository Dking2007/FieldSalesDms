using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Bản trình ban đầu của kế hoạch tuần (BR-14), lưu một lần vào WeeklyPlan.SubmittedSnapshot. Giữ cả tên xã, tên điểm để bản trình
/// vẫn đọc đúng khi danh mục đổi tên sau này.
/// </summary>
public sealed record PlanSnapshot(DateOnly WeekStart, DateTime SubmittedAtUtc, IReadOnlyList<PlanSnapshotDay> Days);

public sealed record PlanSnapshotDay(DateOnly Date, PlanDayType DayType, int[] CommuneIds, string[] CommuneNames, int[] OutletIds, string[] OutletNames);
