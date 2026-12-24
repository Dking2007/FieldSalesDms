namespace FieldSalesDms.Web.Domain;

public enum ImportKind { BranchesAndAreas, Distributors, Products, Reps, LegacyOutlets, DistributorOpeningStock, DistributorShipments }

/// <summary>Xếp từ nhẹ tới nặng, một dòng lấy mức nặng nhất.</summary>
public enum ImportRowStatus { Ok, AutoFixed, PossibleDuplicate, NeedsReview, Error }

/// <summary>Làm gì với dòng khi ghi. Merge và Create chỉ khác nhau ở dòng có thể trùng.</summary>
public enum ImportRowAction { Merge, Create, Skip }

/// <summary>Một file Excel đã đọc, chờ người dùng xem rồi mới ghi vào danh mục (BR-152, BR-184).</summary>
public class ImportBatch
{
    public int Id { get; set; }
    public ImportKind Kind { get; set; }
    public string FileName { get; set; } = "";
    public Guid CreatedById { get; set; }
    public DateTime CreatedAtUtc { get; set; }

    /// <summary>Chọn kèm lúc tải file, ví dụ chuyên viên và tháng của sổ cũ.</summary>
    public Dictionary<string, string> Options { get; set; } = [];
    public List<ImportColumn> Columns { get; set; } = [];
    public List<ImportRow> Rows { get; set; } = [];

    /// <summary>Null là chưa ghi. Đã ghi thì không sửa, không ghi lại.</summary>
    public DateTime? CommittedAtUtc { get; set; }
    public int CommittedCount { get; set; }
}

/// <summary>Cột không phải cột quen thuộc, có thể là cột sản phẩm. Confirmed false thì phải hỏi người nhập.</summary>
public class ImportColumn
{
    public string Header { get; set; } = "";
    public int? ProductId { get; set; }
    public bool Confirmed { get; set; }
}

public class ImportRow
{
    /// <summary>Số dòng trong file Excel.</summary>
    public int No { get; set; }

    /// <summary>Đúng như trong file hoặc như người nhập vừa sửa. Khóa là tên trường, cột sản phẩm thì là tiêu đề cột.</summary>
    public Dictionary<string, string> Raw { get; set; } = [];

    /// <summary>Raw sau khi phần mềm chuẩn hóa.</summary>
    public Dictionary<string, string> Values { get; set; } = [];

    /// <summary>Id tìm được trong danh mục, ví dụ CommuneId.</summary>
    public Dictionary<string, int> Ids { get; set; } = [];
    public ImportRowStatus Status { get; set; }
    public List<string> Messages { get; set; } = [];
    public ImportRowAction Action { get; set; }

    public string Get(string field) => Values.GetValueOrDefault(field, "");

    public void Fix(string field, string value, string message) { Values[field] = value; Mark(ImportRowStatus.AutoFixed, message); }
    public void Duplicate(string message) => Mark(ImportRowStatus.PossibleDuplicate, message);
    public void Review(string message) => Mark(ImportRowStatus.NeedsReview, message);
    public void Error(string message) => Mark(ImportRowStatus.Error, message);

    /// <summary>Ghi được khi bấm nhập.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Writable => Status <= ImportRowStatus.PossibleDuplicate && Action != ImportRowAction.Skip;

    private void Mark(ImportRowStatus status, string message)
    {
        if (status > Status) Status = status;
        Messages.Add(message);
    }
}
