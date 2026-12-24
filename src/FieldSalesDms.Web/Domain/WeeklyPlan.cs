namespace FieldSalesDms.Web.Domain;

/// <summary>Chỉ hai trạng thái lưu (BR-13, không có bước duyệt). "Đang thực hiện", "Đã xong" ở lifecycle.md §3 suy ra từ ngày khi hiển thị.</summary>
public enum PlanStatus { Draft, Submitted }

/// <summary>Loại ngày trong kế hoạch (BR-11): Đi bán, Nhận hàng, Nghỉ.</summary>
public enum PlanDayType { Field, Restock, Off }

/// <summary>
/// Kế hoạch tuần chuyên viên tự lập (BR-10). Bản trình ban đầu chụp một lần vào SubmittedSnapshot (dạng PlanSnapshot), không ghi đè (BR-14);
/// bản hiện tại là các dòng PlanDay*, mỗi lần sửa sau khi trình tăng RevisionNo và có nhật ký sửa đổi.
/// </summary>
public class WeeklyPlan : IAudited, ITimestamped, IRepOwned
{
    public int Id { get; set; }
    public Guid RepId { get; set; }
    public AppUser Rep { get; set; } = null!;
    /// <summary>Luôn là Thứ Hai (BR-01).</summary>
    public DateOnly WeekStart { get; set; }
    public PlanStatus Status { get; set; }
    public DateTime? SubmittedAtUtc { get; set; }
    public bool IsLate { get; set; }
    public string? SubmittedSnapshot { get; set; }
    public int RevisionNo { get; set; }
    public DateTime? LastEditedAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<PlanDay> Days { get; } = [];

    /// <summary>Lúc ghi nhật ký kế hoạch mới chưa có Id nên khóa dựa vào tuần và người.</summary>
    public string AuditKey => Key(WeekStart, RepId);

    public static string Key(DateOnly date, Guid repId) => $"KH-{date:yyyy-MM-dd}-{repId.ToString("N")[..8]}";
}

public class PlanDay : IAudited
{
    public int Id { get; set; }
    public int WeeklyPlanId { get; set; }
    public WeeklyPlan WeeklyPlan { get; set; } = null!;
    public DateOnly Date { get; set; }
    public PlanDayType DayType { get; set; }
    public List<PlanDayCommune> Communes { get; } = [];
    public List<PlanDayOutlet> Outlets { get; } = [];

    /// <summary>Khóa theo ngày của chính dòng này và người lập, để tra nhật ký một ngày.</summary>
    public string AuditKey => WeeklyPlan.Key(Date, WeeklyPlan?.RepId ?? Guid.Empty);
}

public class PlanDayCommune : IAudited
{
    public int Id { get; set; }
    public int PlanDayId { get; set; }
    public PlanDay PlanDay { get; set; } = null!;
    public int CommuneId { get; set; }
    public Commune Commune { get; set; } = null!;

    string IAudited.AuditKey => $"{PlanDay?.AuditKey}/xa-{CommuneId}";
}

public class PlanDayOutlet : IAudited
{
    public int Id { get; set; }
    public int PlanDayId { get; set; }
    public PlanDay PlanDay { get; set; } = null!;
    public int OutletId { get; set; }
    public Outlet Outlet { get; set; } = null!;
    public int Sequence { get; set; }

    string IAudited.AuditKey => $"{PlanDay?.AuditKey}/diem-{OutletId}";
}
