using System.Security.Cryptography;
using System.Text;

namespace FieldSalesDms.Web.Services.Archive;

/// <summary>
/// Khóa khôi phục của kho (BR-166): 24 ký tự Crockford Base32 (120 bit ngẫu nhiên), in thành 6 nhóm XXXX-XXXX-…
/// Bảng chữ không có I, L, O, U; khi nhập, chữ thường được nhận, gạch và dấu cách bị bỏ, O đọc là 0, I và L đọc là 1 (quy ước Crockford).
/// </summary>
public static class RecoveryKey
{
    public const string Alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
    public const int Length = 24;

    public static string Generate()
    {
        var bytes = RandomNumberGenerator.GetBytes(Length * 5 / 8);
        var sb = new StringBuilder(Length);
        int buffer = 0, bits = 0;
        foreach (var b in bytes)
        {
            buffer = (buffer << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                bits -= 5;
                sb.Append(Alphabet[(buffer >> bits) & 31]);
            }
        }
        CryptographicOperations.ZeroMemory(bytes);
        return sb.ToString();
    }

    /// <summary>Dạng in: XXXX-XXXX-XXXX-XXXX-XXXX-XXXX.</summary>
    public static string Format(string key) => string.Join('-', Enumerable.Range(0, key.Length / 4).Select(i => key.Substring(i * 4, 4)));

    public static bool TryNormalize(string? input, out string key)
    {
        key = "";
        if (string.IsNullOrWhiteSpace(input)) return false;
        var sb = new StringBuilder(Length);
        foreach (var raw in input)
        {
            if (raw is '-' or ' ' or '\t') continue;
            var c = char.ToUpperInvariant(raw) switch { 'O' => '0', 'I' or 'L' => '1', var x => x };
            if (!Alphabet.Contains(c)) return false;
            sb.Append(c);
        }
        if (sb.Length != Length) return false;
        key = sb.ToString();
        return true;
    }
}
