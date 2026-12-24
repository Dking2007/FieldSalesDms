namespace FieldSalesDms.Web.Domain;

/// <summary>Vòng đời đối chiếu tháng (BR-73): Draft → WaitingRep → Signed → Approved.</summary>
public enum SettlementStatus { Draft, WaitingRep, Signed, Approved }

/// <summary>
/// Đối chiếu tháng của một chuyên viên (BR-73): chỉ đối chiếu số bao theo từng sản phẩm, mỗi chuyên viên mỗi tháng một bản.
/// Số tính từ chứng từ theo ngày nghiệp vụ; tự lập (Draft) khi có kiểm kê. Khóa theo ngày cuối tháng khi tháng đã chốt sổ (BR-75).
/// </summary>
public class MonthlySettlement : IAudited, IRepOwned, IMonthLocked
{
    public int Id { get; set; }
    public Guid RepId { get; set; }
    public AppUser Rep { get; set; } = null!;
    public int Year { get; set; }
    public int Month { get; set; }
    public SettlementStatus Status { get; set; }
    /// <summary>Σ thành tiền phiếu đơn đã vào sổ, chưa hủy trong tháng (VND).</summary>
    public decimal TotalRevenue { get; set; }
    public int VisitCount { get; set; }
    public int ReceiptCount { get; set; }
    /// <summary>Giải trình chênh lệch (chuyên viên ghi, hoặc Tổng hợp ghi lại sau khi gọi điện).</summary>
    public string? Explanation { get; set; }
    /// <summary>Tồn đầu kỳ là "tạm" vì đối chiếu tháng trước chưa duyệt (BR-173).</summary>
    public bool IsProvisionalOpening { get; set; }
    public Guid? RepSignaturePhotoId { get; set; }
    public DateTime? RepSignedAtUtc { get; set; }
    public DateTime? SentAtUtc { get; set; }
    public Guid? ApprovedById { get; set; }
    public DateTime? ApprovedAtUtc { get; set; }
    /// <summary>SHA-256 của các dòng lúc duyệt; số tính lại khác mã này nghĩa là chứng từ đã đổi sau khi duyệt.</summary>
    public string? ApprovedLinesHash { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public List<MonthlySettlementLine> Lines { get; } = [];

    public string AuditKey => $"DCT-{Year}-{Month:00}-{RepId.ToString("N")[..6]}";

    DateOnly IMonthLocked.LockDate => MonthClose.LastDay(Year, Month);
}

/// <summary>
/// Một sản phẩm trong đối chiếu tháng. BookClosing = Opening + Received − Sold + Adjusted (không gồm phiếu điều chỉnh của chính bản này);
/// Difference = chênh lệch lúc kiểm kê; Corrected = tổng phiếu điều chỉnh lập từ bản này. Còn phải điều chỉnh = Difference − Corrected.
/// </summary>
public class MonthlySettlementLine : IAudited
{
    public int Id { get; set; }
    public int MonthlySettlementId { get; set; }
    public MonthlySettlement MonthlySettlement { get; set; } = null!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int Opening { get; set; }
    public int Received { get; set; }
    public int Sold { get; set; }
    public int Adjusted { get; set; }
    public int BookClosing { get; set; }
    public int Counted { get; set; }
    public int Difference { get; set; }
    public int Corrected { get; set; }

    public int Remaining => Difference - Corrected;

    string IAudited.AuditKey => $"DCT-{MonthlySettlementId}/{ProductId}";
}
