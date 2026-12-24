using FieldSalesDms.Web.Services;

namespace FieldSalesDms.Tests;

/// <summary>Đồng hồ của test: chạy giờ thật, trừ lúc đang đóng băng.</summary>
public sealed class FakeClock : IClock
{
    private readonly SystemClock _real = new();
    private DateTime? _frozen;

    public DateTime UtcNow => _frozen ?? _real.UtcNow;
    public DateOnly BusinessDate(DateTime utc) => _real.BusinessDate(utc);
    public DateTime ToLocal(DateTime utc) => _real.ToLocal(utc);
    public DateTime StartOfDayUtc(DateOnly businessDate) => _real.StartOfDayUtc(businessDate);
    public DateTime FromLocal(DateTime vnLocal) => _real.FromLocal(vnLocal);

    /// <summary>Đóng băng tới khi Dispose. Test trong AppCollection chạy lần lượt nên không giẫm nhau.</summary>
    public IDisposable Freeze(DateTime utc)
    {
        _frozen = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        return new Unfreeze(this);
    }

    private sealed class Unfreeze(FakeClock clock) : IDisposable
    {
        public void Dispose() => clock._frozen = null;
    }
}
