using ClosedXML.Excel;

namespace FieldSalesDms.Web.Services;

/// <summary>Chữ do người dùng nhập ghi vào Excel: bắt đầu bằng = + - @ thì thêm dấu ' để Excel không chạy như công thức (operations-security 3.7).</summary>
public static class ExcelSafe
{
    public static string Text(string? s) => string.IsNullOrEmpty(s) ? "" : s[0] is '=' or '+' or '-' or '@' ? "'" + s : s;

    /// <summary>Ghi chữ vào ô, luôn dạng chữ (giữ số 0 đầu của số điện thoại).</summary>
    public static void Put(IXLCell cell, string? s)
    {
        cell.SetValue(Text(s));
        cell.Style.NumberFormat.Format = "@";
    }
}
