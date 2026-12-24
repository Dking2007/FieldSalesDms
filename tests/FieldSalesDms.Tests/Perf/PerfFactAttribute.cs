namespace FieldSalesDms.Tests.Perf;

/// <summary>
/// Test hiệu năng: chỉ chạy khi có biến môi trường FIELDSALES_PERF=1, để <c>dotnet test</c> thường không phải nạp một năm dữ liệu giả lập.
/// Chạy: <c>FIELDSALES_PERF=1 dotnet test --filter "Category=Perf"</c> (thêm FIELDSALES_PERF_CONN để dùng một CSDL có sẵn).
/// </summary>
public sealed class PerfFactAttribute : FactAttribute
{
    public static bool Enabled => Environment.GetEnvironmentVariable("FIELDSALES_PERF") == "1";

    public PerfFactAttribute()
    {
        if (!Enabled) Skip = "Đặt FIELDSALES_PERF=1 để chạy";
    }
}
