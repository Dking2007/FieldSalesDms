namespace FieldSalesDms.Web.Domain;

/// <summary>Chốt ngày (BR-40): tóm tắt số liệu lúc chốt và chữ ký tay. Sau khi chốt chuyên viên không sửa chứng từ của ngày đó (BR-41).</summary>
public class DayClose : IAudited, IRepOwned, IMonthLocked
{
    public int Id { get; set; }
    public Guid RepId { get; set; }
    public DateOnly BusinessDate { get; set; }
    public DateTime ClosedAtUtc { get; set; }
    /// <summary>Chốt sau 23:59 của ngày đó.</summary>
    public bool IsLate { get; set; }
    /// <summary>Ảnh chữ ký (Photo loại Signature).</summary>
    public Guid? SignaturePhotoId { get; set; }
    /// <summary>jsonb: số phiếu, hàng nhận, bán, doanh thu, tồn cuối ngày lúc chốt.</summary>
    public string Summary { get; set; } = "{}";

    public string AuditKey => $"CN-{BusinessDate:yyyyMMdd}-{RepId.ToString("N")[..6]}";

    DateOnly IMonthLocked.LockDate => BusinessDate;
}
