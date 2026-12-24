namespace FieldSalesDms.Web.Domain;

/// <summary>
/// Kiểm kê cuối tháng của một chuyên viên (BR-72): mỗi tháng một bản, số điền sẵn bằng tồn sổ sách lúc mở form, ký tay.
/// Nộp sau hạn vẫn nhận, IsLate = true. Khóa theo ngày cuối tháng khi tháng đã chốt sổ (BR-75).
/// </summary>
public class StockCount : IAudited, IRepOwned, IMonthLocked
{
    public int Id { get; set; }
    public Guid RepId { get; set; }
    public AppUser Rep { get; set; } = null!;
    public int Year { get; set; }
    public int Month { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    /// <summary>Thời điểm tính tồn sổ sách của các dòng (lúc nộp, trong khóa theo chuyên viên).</summary>
    public DateTime BookAsOfUtc { get; set; }
    /// <summary>Ảnh chữ ký (Photo loại Signature).</summary>
    public Guid? SignaturePhotoId { get; set; }
    public bool IsLate { get; set; }
    public List<StockCountLine> Lines { get; } = [];

    public string AuditKey => $"KK-{Year}-{Month:00}-{RepId.ToString("N")[..6]}";

    DateOnly IMonthLocked.LockDate => MonthClose.LastDay(Year, Month);
}

/// <summary>Một sản phẩm trong bản kiểm kê: tồn sổ sách lúc kiểm và số đếm được. Chênh lệch = CountedQuantity − BookQuantity.</summary>
public class StockCountLine : IAudited
{
    public int Id { get; set; }
    public int StockCountId { get; set; }
    public StockCount StockCount { get; set; } = null!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public int BookQuantity { get; set; }
    public int CountedQuantity { get; set; }

    string IAudited.AuditKey => $"KK-{StockCountId}/{ProductId}";
}
