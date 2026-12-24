namespace FieldSalesDms.Web.Domain;

/// <summary>Chuẩn bị → Đang chạy → Đối chiếu tháng → Đã chốt (BR-171). Lưu chữ.</summary>
public enum SessionStatus { Preparing, Open, Closing, Closed }

/// <summary>
/// Phiên tháng của cả phòng (BR-171): một phiên mỗi tháng. Chứng từ không lưu mã phiên, thuộc phiên theo ngày nghiệp vụ (BR-171, BR-178).
/// Tự chuyển Đang chạy lúc 00:00 ngày 1 giờ Việt Nam (BR-172), sang Đối chiếu tháng khi hết tháng, Đã chốt khi chốt sổ (BR-177).
/// </summary>
public class MonthSession : IAudited
{
    public int Id { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public SessionStatus Status { get; set; }
    /// <summary>Người phát hành; null khi phần mềm tự mở phiên chưa ai chuẩn bị.</summary>
    public Guid? OpenedById { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    /// <summary>Lúc chuyển Đang chạy.</summary>
    public DateTime? OpenedAtUtc { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
    /// <summary>jsonb: Tổng kết phiên tạo lúc chốt sổ (BR-177).</summary>
    public string? ReviewJson { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public List<SessionDirective> Directives { get; } = [];

    public string AuditKey => $"{Month:00}/{Year}";

    public DateOnly FirstDay => new(Year, Month, 1);
    public DateOnly LastDay => MonthClose.LastDay(Year, Month);
}

/// <summary>
/// Hướng xử lý của phòng (BR-172): tối đa 5, mỗi mục có người lo và cách đo. Người lo là vai trò (kèm phân hiệu nếu cần),
/// không phải một chuyên viên (BR-219); không có chỉ số bán của từng chuyên viên (BR-114).
/// </summary>
public class SessionDirective : IAudited
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public MonthSession Session { get; set; } = null!;
    /// <summary>1–5.</summary>
    public int Order { get; set; }
    public string Text { get; set; } = "";
    /// <summary>Vai trò lo việc: Admin, Supervisor, Analyst (AppRoles).</summary>
    public string OwnerRole { get; set; } = "";
    /// <summary>Phân hiệu lo việc (tùy chọn, thường đi với Giám sát).</summary>
    public int? OwnerBranchId { get; set; }
    /// <summary>Cách đo, xem DirectiveMetrics: Manual, NewProductCoveragePct:{productId}, ReceivedQty, OpenSupplementRequests.</summary>
    public string Metric { get; set; } = "";
    public decimal? TargetValue { get; set; }
    public decimal? ActualValue { get; set; }
    public DateTime? ActualAtUtc { get; set; }

    public string AuditKey => $"HXL-{SessionId}-{Order}";
}

/// <summary>Lần đầu chuyên viên thấy thẻ Đầu tháng (BR-175). Chỉ để biết, không chặn gì.</summary>
public class SessionAck
{
    public int SessionId { get; set; }
    public Guid RepId { get; set; }
    public DateTime SeenAtUtc { get; set; }
}

/// <summary>Tồn đầu phiên của một chuyên viên, một sản phẩm (BR-173). Tạm khi tháng trước chưa chốt sổ.</summary>
public class SessionOpeningStock
{
    public int Id { get; set; }
    public int SessionId { get; set; }
    public Guid RepId { get; set; }
    public int ProductId { get; set; }
    public int Qty { get; set; }
    public bool IsProvisional { get; set; }
    public DateTime ComputedAtUtc { get; set; }
}
