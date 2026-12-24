namespace FieldSalesDms.Web.Domain;

/// <summary>Open: chờ chuyên viên; Responded: đã bổ sung, chờ Tổng hợp xem; Closed: đạt; Returned: trả lại, chuyên viên làm lại (BR-71).</summary>
public enum SupplementStatus { Open, Responded, Closed, Returned }

/// <summary>Chuyên viên được bổ sung đúng phần nào (BR-71): ảnh, giải trình, chữ ký, thông tin điểm bán, hoặc làm trên màn của phần mềm.</summary>
public enum SupplementKind { Photo, Explanation, Signature, OutletInfo, DoInApp }

/// <summary>
/// Yêu cầu bổ sung hồ sơ (BR-71, BR-148). Tổng hợp tạo từ một dòng hồ sơ thiếu; chuyên viên bổ sung đúng phần được yêu cầu kể cả khi ngày đã chốt,
/// nhưng không khi tháng đã chốt sổ. EntityId: id phiếu, "yyyy-MM-dd" cho ngày/tuần, "yyyy-MM" cho tháng. Quá hạn tính, không lưu.
/// </summary>
public class SupplementRequest : IAudited, IRepOwned
{
    public int Id { get; set; }
    public Guid RepId { get; set; }
    public AppUser Rep { get; set; } = null!;
    /// <summary>Loại hồ sơ thiếu (C1..C9), lưu tên enum.</summary>
    public ComplianceIssue CheckCode { get; set; }
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    /// <summary>Chứng từ liên quan, viết sẵn để chuyên viên đọc, ví dụ "Phiếu đơn Tạp hóa Hòa · 12/12".</summary>
    public string Subject { get; set; } = "";
    public string Message { get; set; } = "";
    public DateOnly DueDate { get; set; }
    public SupplementStatus Status { get; set; }
    public Guid CreatedById { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? RespondedAtUtc { get; set; }
    public string? ResponseNote { get; set; }
    /// <summary>Ảnh hoặc chữ ký chuyên viên vừa bổ sung, để Tổng hợp xem lại cạnh yêu cầu.</summary>
    public Guid? ResponsePhotoId { get; set; }
    public Guid? ClosedById { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
    public string? ReturnNote { get; set; }
    /// <summary>Quá hạn thêm 3 ngày thì báo Giám sát phân hiệu (BR-148), job đêm đặt.</summary>
    public DateTime? EscalatedAtUtc { get; set; }

    public string AuditKey => $"YC-{EntityType}-{EntityId}-{RepId.ToString("N")[..6]}";

    /// <summary>Quá hạn (BR-148): còn chờ chuyên viên mà đã qua hạn.</summary>
    public bool IsOverdue(DateOnly today) => Status is SupplementStatus.Open or SupplementStatus.Returned && today > DueDate;

    public static bool IsActive(SupplementStatus s) => s is SupplementStatus.Open or SupplementStatus.Responded or SupplementStatus.Returned;

    public static SupplementKind KindOf(ComplianceIssue issue) => issue switch
    {
        ComplianceIssue.MissingPhoto or ComplianceIssue.ReceiptPending => SupplementKind.Photo,
        ComplianceIssue.LocationUnexplained => SupplementKind.Explanation,
        ComplianceIssue.DayNotClosed => SupplementKind.Signature,
        ComplianceIssue.OutletIncomplete => SupplementKind.OutletInfo,
        _ => SupplementKind.DoInApp,
    };
}
