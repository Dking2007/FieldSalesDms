namespace FieldSalesDms.Web.Services;

/// <summary>Kiểu một cột của bảng báo cáo, quyết định định dạng số trong Excel (excel-templates.md §1).</summary>
public enum ColumnKind { Text, Integer, Money, Decimal, Percent }

/// <summary>Một cột: tiêu đề tiếng Việt, kiểu, có cộng ở dòng tổng không (dòng tổng là công thức SUM).</summary>
public sealed record ReportColumn(string Header, ColumnKind Kind, bool Sum = false);

/// <summary>Bảng báo cáo dùng chung cho xem trước trên trang và xuất Excel (A9, A24), để hai nơi luôn cùng số.</summary>
public sealed record ReportTable(IReadOnlyList<ReportColumn> Columns, IReadOnlyList<object?[]> Rows)
{
    public static readonly ReportTable Empty = new([], []);
}
