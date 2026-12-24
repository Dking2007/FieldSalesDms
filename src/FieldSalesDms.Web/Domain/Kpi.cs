namespace FieldSalesDms.Web.Domain;

/// <summary>Nhóm KPI (BR-111): Kết quả, Hoạt động, Kỷ luật. Lưu dạng chữ.</summary>
public enum KpiGroup { Result, Activity, Discipline }

/// <summary>
/// Một KPI trong bộ mặc định (BR-111). Trưởng phòng sửa trọng số, mục tiêu chung, bật/tắt (A25, quyền kpi.manage).
/// K01, K02 không có mục tiêu (mốc tự tính, BR-114); K03 mục tiêu là độ phủ trung bình toàn phòng của chính sản phẩm đó.
/// Code là mã nội bộ, giao diện chỉ hiện Name.
/// </summary>
public class KpiDefinition : IAudited
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public KpiGroup Group { get; set; }
    public int Weight { get; set; }
    public decimal? DefaultTarget { get; set; }
    /// <summary>Đơn vị hiển thị: %, VND, bao, phiếu/ngày, điểm.</summary>
    public string Unit { get; set; } = "";
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    /// <summary>Nhật ký hiện tên KPI, không hiện mã nội bộ.</summary>
    string IAudited.AuditKey => Name;
}

/// <summary>Mục tiêu riêng của một chuyên viên trong một tháng, đè mục tiêu chung cho K04..K12 (BR-114). Không có dòng cho K01, K02, K03 (tự tính).</summary>
public class KpiTarget : IAudited, IRepOwned
{
    public int Id { get; set; }
    public Guid RepId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public string KpiCode { get; set; } = "";
    public decimal Target { get; set; }

    string IAudited.AuditKey => $"{FieldSalesDms.Web.Data.Seed.DefaultKpis.NameOf(KpiCode)} {Month:00}/{Year} · {RepId.ToString("N")[..8]}";
}

/// <summary>
/// Kết quả một KPI của một chuyên viên trong một tháng (số tạm tính hằng đêm, chốt khi chốt sổ, BR-116).
/// Score null: chưa chấm được, MissingReason nói vì sao (BR-183), ví dụ <see cref="KpiMissing.NoBaseline"/>.
/// </summary>
public class KpiResult : IRepOwned
{
    public int Id { get; set; }
    public Guid RepId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    public string KpiCode { get; set; } = "";
    public decimal? Actual { get; set; }
    public decimal? Target { get; set; }
    public decimal? Score { get; set; }
    /// <summary>Mục tiêu lấy từ đâu (<see cref="KpiTargetSource"/>), để giao diện ghi "Bình quân 3 tháng"…</summary>
    public string? TargetSource { get; set; }
    public string? MissingReason { get; set; }
    public bool IsFinal { get; set; }
}

/// <summary>Tổng điểm tháng của một chuyên viên (BR-112, 113). GroupScores jsonb: {"Result":107.14,"Activity":63.86,"Discipline":93.39}.</summary>
public class KpiMonthlyScore : IRepOwned
{
    public int Id { get; set; }
    public Guid RepId { get; set; }
    public int Year { get; set; }
    public int Month { get; set; }
    /// <summary>Số ngày làm việc của chuyên viên trong tháng tính đến AsOf (trừ ngày Nghỉ, BR-115); trọng số khi tính điểm năm (BR-110).</summary>
    public int WorkingDays { get; set; }
    public decimal? TotalScore { get; set; }
    public string? Grade { get; set; }
    public string GroupScores { get; set; } = "{}";
    public bool IsFinal { get; set; }
    /// <summary>Số tạm tính đến hết ngày này.</summary>
    public DateOnly AsOf { get; set; }
    public DateTime ComputedAtUtc { get; set; }
    /// <summary>Chuyên viên mới (NewRepDays): vẫn chấm nhưng không xếp hạng (BR-146).</summary>
    public bool IsNewRep { get; set; }
}

/// <summary>Lý do KPI chưa chấm được (BR-183). Mã nội bộ, giao diện đổi ra câu tiếng Việt qua KpiLabels.</summary>
public static class KpiMissing
{
    public const string NoBaseline = "NoBaseline";
    public const string NoNewProduct = "NoNewProduct";
    public const string NoDepartmentCoverage = "NoDepartmentCoverage";
    public const string AwaitingSettlement = "AwaitingSettlement";
    public const string NoWorkingDays = "NoWorkingDays";
    public const string NoOutlets = "NoOutlets";
}

/// <summary>Nguồn mục tiêu của KpiResult.</summary>
public static class KpiTargetSource
{
    public const string SameMonthLastYear = "SameMonthLastYear";
    public const string Last3MonthAverage = "Last3MonthAverage";
    public const string DepartmentAverage = "DepartmentAverage";
    public const string Default = "Default";
    public const string RepOverride = "RepOverride";
}

/// <summary>
/// Tổng hợp vị trí một ngày của một chuyên viên, giữ lại sau khi điểm vị trí quá LocationRetentionMonths bị xóa (BR-126).
/// </summary>
public class TravelDaySummary : IRepOwned
{
    public int Id { get; set; }
    public Guid RepId { get; set; }
    public DateOnly BusinessDate { get; set; }
    public DateTime? FirstAtUtc { get; set; }
    public DateTime? LastAtUtc { get; set; }
    public int PlacesCount { get; set; }
    public double EstimatedMeters { get; set; }
    public int PingCount { get; set; }
}
