namespace FieldSalesDms.Web.Jobs;

/// <summary>Cấu hình mục "Jobs" trong appsettings.json.</summary>
public class JobOptions
{
    public bool Enabled { get; set; } = true;
    public int TickSeconds { get; set; } = 60;
    /// <summary>Máy tắt mấy ngày thì chạy bù tối đa bấy nhiêu ngày, cũ trước.</summary>
    public int CatchUpDays { get; set; } = 3;
    public int MaxAttempts { get; set; } = 3;
    /// <summary>Dòng Running cũ hơn chừng này phút (máy tắt giữa chừng) coi như hỏng, được chạy lại.</summary>
    public int StaleRunningMinutes { get; set; } = 120;
}
