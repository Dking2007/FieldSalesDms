namespace FieldSalesDms.Web.Domain;

public enum JobRunStatus { Running, Finished, Failed }

/// <summary>Một lần chạy job đêm cho một ngày nghiệp vụ. Mỗi (Name, BusinessDate) một dòng; chạy lại thì tăng Attempts (ops-security 2.9).</summary>
public class JobRun
{
    public long Id { get; set; }
    public string Name { get; set; } = "";
    public DateOnly BusinessDate { get; set; }
    public DateTime StartedAtUtc { get; set; }
    public DateTime? FinishedAtUtc { get; set; }
    public JobRunStatus Status { get; set; }
    public int Attempts { get; set; }
    /// <summary>Thông điệp lỗi, tối đa 2000 ký tự; bản đầy đủ nằm trong log.</summary>
    public string? Error { get; set; }
}
