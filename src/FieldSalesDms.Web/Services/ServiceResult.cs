namespace FieldSalesDms.Web.Services;

/// <summary>Kết quả một thao tác. Errors theo tên ô nhập để hiện lỗi ngay dưới ô (BR-97); khóa rỗng là lỗi chung của cả form.</summary>
public sealed record ServiceResult<T>(T? Value, IReadOnlyDictionary<string, string> Errors)
{
    private static readonly IReadOnlyDictionary<string, string> None = new Dictionary<string, string>();

    public bool Ok => Errors.Count == 0;
    public string? Error => Errors.Values.FirstOrDefault();

    public static ServiceResult<T> Success(T value) => new(value, None);
    public static ServiceResult<T> Fail(string message) => Fail("", message);
    public static ServiceResult<T> Fail(string field, string message) => new(default, new Dictionary<string, string> { [field] = message });
    public static ServiceResult<T> Fail(IReadOnlyDictionary<string, string> errors) => new(default, errors);
}
