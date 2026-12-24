using System.Globalization;
using System.Text;

namespace FieldSalesDms.Web.Services;

/// <summary>Chữ để tìm không dấu (BR-92): cột SearchText lưu chữ đã gập, câu tìm cũng gập rồi mới so.</summary>
public static class TextSearch
{
    /// <summary>Bỏ dấu, viết thường, gộp khoảng trắng. "đ" không tách được bằng Unicode nên đổi tay.</summary>
    public static string Fold(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var sb = new StringBuilder(s.Length);
        foreach (var c in s.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (!char.IsWhiteSpace(c)) sb.Append(c is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(c));
            else if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Các từ phải có mặt trong SearchText. Các cụm số đứng liền nhau được ghép thêm thành một từ, để gõ "345 678" vẫn ra số điện thoại.</summary>
    public static IReadOnlyList<string> Tokens(string? query)
    {
        var tokens = new List<string>();
        var digits = "";
        void FlushDigits()
        {
            if (digits.Length >= 3) tokens.Add(digits);
            digits = "";
        }

        foreach (var word in Fold(query).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.All(c => char.IsAsciiDigit(c) || c is '.' or '-' or '+'))
            {
                var d = Digits(word);
                if (d.Length > 0) { tokens.Add(d); digits += d; }
            }
            else
            {
                FlushDigits();
                tokens.Add(word);
            }
        }
        FlushDigits();
        return tokens.Distinct().ToList();
    }

    public static string ForOutlet(string name, string? ownerName, string? phone, string? secondaryPhone) =>
        string.Join(' ', new[] { Fold(name), Fold(ownerName), Digits(phone), Digits(secondaryPhone) }.Where(x => x.Length > 0));

    private static string Digits(string? s) => new((s ?? "").Where(char.IsAsciiDigit).ToArray());
}
