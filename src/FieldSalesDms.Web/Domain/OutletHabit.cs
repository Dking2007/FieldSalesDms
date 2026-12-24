namespace FieldSalesDms.Web.Domain;

/// <summary>Buổi hay mua: sáng trước 11h, trưa 11–14h, chiều sau 14h (lifecycle §1.4 bước 4).</summary>
public enum Daypart { Morning, Midday, Afternoon }

/// <summary>Thói quen mua của một điểm bán, job đêm ghi lại (BR-139, BR-158). Một dòng mỗi điểm.</summary>
public class OutletHabit
{
    public int OutletId { get; set; }
    /// <summary>jsonb [{productId, pct}].</summary>
    public string ProductMix { get; set; } = "[]";
    /// <summary>jsonb [{productId, qty}].</summary>
    public string UsualQuantities { get; set; } = "[]";
    public decimal? AvgOrderValue { get; set; }
    public DayOfWeek? PreferredWeekday { get; set; }
    public Daypart? PreferredDaypart { get; set; }
    public decimal? SuccessRate90d { get; set; }
    public decimal? Trend90dPct { get; set; }
    public DateTime ComputedAtUtc { get; set; }
}

public enum HabitSignalKind { CycleStretch, QtyDrop, ProductDropped, ProductAdded, NoSaleStreak, CompetitorNote }

/// <summary>Tín hiệu thói quen thay đổi (BR-159): mở khi phát hiện, đóng khi hết đúng.</summary>
public class HabitSignal
{
    public int Id { get; set; }
    public int OutletId { get; set; }
    public HabitSignalKind Kind { get; set; }
    public int? ProductId { get; set; }
    public DateOnly OpenedOn { get; set; }
    public DateOnly? ClosedOn { get; set; }
    /// <summary>jsonb tùy loại tín hiệu.</summary>
    public string? Detail { get; set; }
}

/// <summary>Mỗi lần điểm bán đổi giai đoạn (BR-130). ChangedById null = job đêm.</summary>
public class OutletStageHistory
{
    public long Id { get; set; }
    public int OutletId { get; set; }
    public LifecycleStage FromStage { get; set; }
    public LifecycleStage ToStage { get; set; }
    public DateTime ChangedAtUtc { get; set; }
    public Guid? ChangedById { get; set; }
    public string? Reason { get; set; }
}

/// <summary>Nhãn trên thẻ điểm bán (BR-102), tính khi đọc, không lưu.</summary>
[Flags]
public enum OutletLabels { None = 0, New = 1, Stale = 2, Dormant = 4, License = 8, Unverified = 16, NoNewProduct = 32, Comeback = 64 }
