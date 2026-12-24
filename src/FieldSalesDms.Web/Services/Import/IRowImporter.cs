using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services.Import;

/// <summary>Cách kiểm và ghi một loại file. Đọc file, xem trước, sửa dòng, giao dịch nằm ở ImportService.</summary>
public interface IRowImporter
{
    ImportKind Kind { get; }
    /// <summary>Cột đầu tiên là cột mốc, bắt buộc có trong file.</summary>
    IReadOnlyList<ImportField> Fields { get; }
    /// <summary>Các cột lạ là cột sản phẩm.</summary>
    bool HasProductColumns => false;
    /// <summary>Dòng có thể trùng vẫn được chọn thêm riêng.</summary>
    bool CanCreateDuplicate => false;

    /// <summary>Kiểm mọi dòng: lúc gọi thì Values bằng Raw, chưa có thông báo nào. Không ghi gì.</summary>
    Task CheckAsync(UserScope s, ImportBatch batch);

    /// <summary>Ghi các dòng được phép, trong giao dịch có sẵn. Trả số dòng đã ghi; hỏng thì ném ImportFileException để bỏ cả lô.</summary>
    Task<int> CommitAsync(UserScope s, ImportBatch batch, IReadOnlyList<ImportRow> rows);
}

public static class ImportRowHelp
{
    /// <summary>Tìm theo tên, bỏ qua dấu và hoa thường (khóa của byName là TextSearch.Fold). Không thấy hoặc thấy nhiều thì báo lỗi ở dòng.</summary>
    public static T? FindByName<T>(this ImportRow row, ILookup<string, T> byName, string field, string what) where T : class
    {
        var found = byName[TextSearch.Fold(row.Get(field))].ToList();
        if (found.Count == 1) return found[0];
        row.Error(found.Count == 0 ? $"Không tìm thấy {what} {row.Get(field)}" : $"Có {found.Count} {what} tên {row.Get(field)}");
        return null;
    }

    /// <summary>Chuẩn hóa số điện thoại, báo chỗ đã tự sửa. Trả số đã chuẩn hóa, null khi trống hoặc sai.</summary>
    public static string? CheckPhone(this ImportRow row, string field)
    {
        var raw = row.Get(field);
        var fix = PhoneNumber.Fix(raw);
        if (fix.Kind == PhoneFixKind.Invalid) row.Error($"Số điện thoại chưa đúng: {raw}");
        else if (fix.Value is { } v && raw.Replace(" ", "") == v) row.Values[field] = v; // chỉ khác cách viết, không cần báo
        else if (fix.Value is not null && fix.Note is not null) row.Fix(field, fix.Value, fix.Note);
        return fix.Value;
    }

    /// <summary>Ghi hỏng một dòng thì bỏ cả lô, nói rõ dòng nào.</summary>
    public static T OrThrow<T>(this ServiceResult<T> result, ImportRow row) =>
        result.Ok ? result.Value! : throw new ImportFileException($"Dòng {row.No}: {result.Error}");
}
