using System.Globalization;
using FieldSalesDms.Web.Data.Seed;

namespace FieldSalesDms.Web.Services;

/// <summary>Kiểm giá trị cấu hình theo kiểu và giới hạn trong DefaultSettings. Trả câu lỗi tiếng Việt, hoặc null nếu hợp lệ.</summary>
public static class SettingRules
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    public static string? Validate(DefaultSettings.Item meta, string value)
    {
        value = value.Trim();
        if (value.Length == 0) return meta.AllowEmpty ? null : "Chưa nhập giá trị.";
        return meta.Kind switch
        {
            SettingKind.Int => long.TryParse(value, NumberStyles.Integer | NumberStyles.AllowThousands, Vi, out var i) && InRange(meta, i)
                ? null : $"Nhập số nguyên từ {Num(meta.Min)} đến {Num(meta.Max)}.",
            SettingKind.Decimal => decimal.TryParse(value, NumberStyles.Number, Vi, out var d) && InRange(meta, (double)d)
                ? null : $"Nhập số từ {Num(meta.Min)} đến {Num(meta.Max)}, phần lẻ viết sau dấu phẩy (ví dụ 0,4).",
            SettingKind.Bool => value is "true" or "false" ? null : "Chọn Có hoặc Không.",
            SettingKind.IntList => List(meta, value),
            SettingKind.TimeRange => TimeRange(value),
            SettingKind.WeekdayRange => Weekdays(value),
            _ => value.Length > 200 ? "Nhập tối đa 200 ký tự." : null,
        };
    }

    private static bool InRange(DefaultSettings.Item m, double v) => (m.Min is not { } lo || v >= lo) && (m.Max is not { } hi || v <= hi);

    private static string Num(double? v) => v is { } x ? x.ToString(x >= 10000 ? "#,0" : "0.##", Vi) : "";

    private static string? List(DefaultSettings.Item m, string value)
    {
        var parts = value.Split(',', StringSplitOptions.TrimEntries);
        var nums = new List<long>();
        foreach (var p in parts)
        {
            if (!long.TryParse(p, NumberStyles.Integer | NumberStyles.AllowThousands, Vi, out var n)) return Shape(m);
            nums.Add(n);
        }
        if (m.Count is { } c && nums.Count != c) return Shape(m);
        for (var i = 1; i < nums.Count; i++)
        {
            if (m.Order == ListOrder.Descending && nums[i] >= nums[i - 1]) return Shape(m);
            if (m.Order == ListOrder.Ascending && nums[i] <= nums[i - 1]) return Shape(m);
        }
        return nums.All(n => InRange(m, n)) ? null : $"Mỗi số phải từ {Num(m.Min)} đến {Num(m.Max)}.";
    }

    private static string Shape(DefaultSettings.Item m)
    {
        var count = m.Count is { } c ? $"{c} số" : "các số";
        var order = m.Order switch { ListOrder.Descending => " giảm dần", ListOrder.Ascending => " tăng dần", _ => "" };
        return $"Nhập {count}{order}, cách nhau bởi dấu phẩy.";
    }

    private static string? TimeRange(string value)
    {
        var parts = value.Split('-', StringSplitOptions.TrimEntries);
        if (parts.Length != 2 || !TimeOnly.TryParseExact(parts[0], "HH:mm", out var from) || !TimeOnly.TryParseExact(parts[1], "HH:mm", out var to))
            return "Nhập giờ dạng 06:00-20:00.";
        return from < to ? null : "Giờ bắt đầu phải trước giờ kết thúc.";
    }

    private static string? Weekdays(string value)
    {
        const string err = "Nhập ngày trong tuần dạng 1-6 hoặc 1-5,7 (1 là Thứ Hai, 7 là Chủ nhật).";
        foreach (var part in value.Split(',', StringSplitOptions.TrimEntries))
        {
            var r = part.Split('-', StringSplitOptions.TrimEntries);
            if (r.Length > 2 || !int.TryParse(r[0], out var a) || !int.TryParse(r[^1], out var b) || a < 1 || b > 7 || a > b) return err;
        }
        return null;
    }
}
