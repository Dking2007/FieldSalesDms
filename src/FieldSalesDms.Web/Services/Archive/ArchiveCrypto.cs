using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace FieldSalesDms.Web.Services.Archive;

/// <summary>Sai mật khẩu, sai khóa khôi phục.</summary>
public sealed class ArchiveAccessDeniedException(string message) : Exception(message);

/// <summary>Tệp gói bị sửa, bị cắt, bị đảo khối hoặc không đúng định dạng.</summary>
public sealed class ArchiveTamperedException(string message) : Exception(message);

/// <summary>
/// Mã hóa gói lưu trữ (BR-164), chỉ dùng System.Security.Cryptography.
/// <code>
/// Phần đầu 64 byte (bản rõ, cũng là đầu AAD): "BSARCH01"(8) | version(1)=1 | chunkSize(4, BE) | noncePrefix(4) | packageGuid(16) | 0x00 × 31
/// Khối i: bản mã_i (≤ chunkSize) || thẻ_i (16); nonce_i = noncePrefix || BE(uint64 i); aad_i = phần đầu || BE(uint64 i) || isFinal(1)
/// Bản rõ rỗng vẫn có đúng 1 khối cuối dài 0.
/// </code>
/// Thẻ từng khối phát hiện sửa byte; số thứ tự trong nonce và AAD phát hiện đảo khối; cờ khối cuối phát hiện bị cắt.
/// </summary>
public static class ArchiveCrypto
{
    public const int HeaderSize = 64, TagSize = 16, KeySize = 32, SaltSize = 16, NonceSize = 12, NoncePrefixSize = 4;
    public const int DefaultChunkSize = 1 << 20, MaxChunkSize = 16 << 20;
    /// <summary>PBKDF2-SHA256 600.000 vòng (BR-164).</summary>
    public const int Iterations = 600_000;
    private static readonly byte[] Magic = "BSARCH01"u8.ToArray();

    /// <summary>Khóa 32 byte từ mật khẩu. Mật khẩu chuẩn hóa NFC để chữ có dấu gõ bằng bộ gõ khác nhau vẫn ra cùng khóa.</summary>
    public static byte[] DeriveKey(string secret, byte[] salt, int iterations = Iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(secret.Normalize(NormalizationForm.FormC)), salt, iterations, HashAlgorithmName.SHA256, KeySize);

    public static byte[] NewDek() => RandomNumberGenerator.GetBytes(KeySize);

    /// <summary>AES-256-GCM một lần: trả bản mã || thẻ.</summary>
    public static byte[] Seal(byte[] key, byte[] nonce, byte[] plain, byte[] aad)
    {
        var output = new byte[plain.Length + TagSize];
        using var gcm = new AesGcm(key, TagSize);
        gcm.Encrypt(nonce, plain, output.AsSpan(0, plain.Length), output.AsSpan(plain.Length), aad);
        return output;
    }

    /// <summary>Ngược của Seal; sai khóa hoặc dữ liệu bị sửa thì ném AuthenticationTagMismatchException.</summary>
    public static byte[] Open(byte[] key, byte[] nonce, byte[] sealedData, byte[] aad)
    {
        if (sealedData.Length < TagSize) throw new AuthenticationTagMismatchException();
        var plain = new byte[sealedData.Length - TagSize];
        using var gcm = new AesGcm(key, TagSize);
        gcm.Decrypt(nonce, sealedData.AsSpan(0, plain.Length), sealedData.AsSpan(plain.Length), plain, aad);
        return plain;
    }

    /// <summary>Bọc khóa dữ liệu bằng khóa từ mật khẩu, AAD là mã gói. Thẻ GCM của lần bọc là phần kiểm mật khẩu.</summary>
    public static (byte[] Wrapped, byte[] Nonce) WrapDek(byte[] dek, string password, byte[] salt, Guid packageGuid, int iterations = Iterations)
    {
        var kek = DeriveKey(password, salt, iterations);
        try
        {
            var nonce = RandomNumberGenerator.GetBytes(NonceSize);
            return (Seal(kek, nonce, dek, packageGuid.ToByteArray()), nonce);
        }
        finally { CryptographicOperations.ZeroMemory(kek); }
    }

    public static byte[] UnwrapDek(byte[] wrapped, byte[] nonce, string password, byte[] salt, Guid packageGuid, int iterations = Iterations)
    {
        var kek = DeriveKey(password, salt, iterations);
        try { return Open(kek, nonce, wrapped, packageGuid.ToByteArray()); }
        catch (CryptographicException) { throw new ArchiveAccessDeniedException("Sai mật khẩu."); }
        finally { CryptographicOperations.ZeroMemory(kek); }
    }

    /// <summary>Mã hóa cả luồng theo khối; trả tiền tố nonce đã dùng.</summary>
    public static async Task<byte[]> EncryptAsync(Stream plain, Stream cipher, byte[] dek, Guid packageGuid, CancellationToken ct = default, int chunkSize = DefaultChunkSize)
    {
        if (chunkSize is < 1 or > MaxChunkSize) throw new ArgumentOutOfRangeException(nameof(chunkSize));
        var prefix = RandomNumberGenerator.GetBytes(NoncePrefixSize);
        var header = Header(chunkSize, prefix, packageGuid);
        await cipher.WriteAsync(header, ct);

        using var gcm = new AesGcm(dek, TagSize);
        var (cur, next) = (new byte[chunkSize], new byte[chunkSize]);
        var curLen = await plain.ReadAtLeastAsync(cur, chunkSize, throwOnEndOfStream: false, ct);
        var output = new byte[chunkSize + TagSize];
        for (ulong i = 0; ; i++)
        {
            var nextLen = curLen == chunkSize ? await plain.ReadAtLeastAsync(next, chunkSize, throwOnEndOfStream: false, ct) : 0;
            var isFinal = nextLen == 0;
            gcm.Encrypt(ChunkNonce(prefix, i), cur.AsSpan(0, curLen), output.AsSpan(0, curLen), output.AsSpan(curLen, TagSize), ChunkAad(header, i, isFinal));
            await cipher.WriteAsync(output.AsMemory(0, curLen + TagSize), ct);
            if (isFinal) break;
            (cur, next, curLen) = (next, cur, nextLen);
        }
        CryptographicOperations.ZeroMemory(cur);
        CryptographicOperations.ZeroMemory(next);
        return prefix;
    }

    /// <summary>Giải mã cả luồng. Khối sai thẻ, đảo khối, mất khối cuối, sai phần đầu → ArchiveTamperedException. Nơi gọi bỏ phần bản rõ đã ghi khi có lỗi.</summary>
    public static async Task DecryptAsync(Stream cipher, Stream plain, byte[] dek, Guid packageGuid, CancellationToken ct = default)
    {
        var header = new byte[HeaderSize];
        if (await cipher.ReadAtLeastAsync(header, HeaderSize, throwOnEndOfStream: false, ct) != HeaderSize) throw Tampered();
        if (!header.AsSpan(0, 8).SequenceEqual(Magic) || header[8] != 1) throw Tampered();
        var chunkSize = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(9, 4));
        if (chunkSize is < 1 or > MaxChunkSize) throw Tampered();
        var prefix = header.AsSpan(13, NoncePrefixSize).ToArray();
        if (!CryptographicOperations.FixedTimeEquals(header.AsSpan(17, 16), packageGuid.ToByteArray())) throw Tampered();
        if (header.AsSpan(33).ContainsAnyExcept((byte)0)) throw Tampered();

        var record = chunkSize + TagSize;
        using var gcm = new AesGcm(dek, TagSize);
        var (cur, next) = (new byte[record], new byte[record]);
        var plainBuf = new byte[chunkSize];
        var curLen = await cipher.ReadAtLeastAsync(cur, record, throwOnEndOfStream: false, ct);
        if (curLen < TagSize) throw Tampered();
        for (ulong i = 0; ; i++)
        {
            var nextLen = curLen == record ? await cipher.ReadAtLeastAsync(next, record, throwOnEndOfStream: false, ct) : 0;
            var isFinal = nextLen == 0;
            if (!isFinal && nextLen < TagSize) throw Tampered();
            var len = curLen - TagSize;
            try { gcm.Decrypt(ChunkNonce(prefix, i), cur.AsSpan(0, len), cur.AsSpan(len, TagSize), plainBuf.AsSpan(0, len), ChunkAad(header, i, isFinal)); }
            catch (CryptographicException) { throw Tampered(); }
            await plain.WriteAsync(plainBuf.AsMemory(0, len), ct);
            if (isFinal) break;
            (cur, next, curLen) = (next, cur, nextLen);
        }
        CryptographicOperations.ZeroMemory(plainBuf);
    }

    private static ArchiveTamperedException Tampered() => new("Tệp gói đã bị thay đổi hoặc bị hỏng.");

    private static byte[] Header(int chunkSize, byte[] prefix, Guid packageGuid)
    {
        var h = new byte[HeaderSize];
        Magic.CopyTo(h, 0);
        h[8] = 1;
        BinaryPrimitives.WriteInt32BigEndian(h.AsSpan(9, 4), chunkSize);
        prefix.CopyTo(h, 13);
        packageGuid.ToByteArray().CopyTo(h, 17);
        return h;
    }

    private static byte[] ChunkNonce(byte[] prefix, ulong index)
    {
        var n = new byte[NonceSize];
        prefix.CopyTo(n, 0);
        BinaryPrimitives.WriteUInt64BigEndian(n.AsSpan(NoncePrefixSize), index);
        return n;
    }

    private static byte[] ChunkAad(byte[] header, ulong index, bool isFinal)
    {
        var a = new byte[HeaderSize + 9];
        header.CopyTo(a, 0);
        BinaryPrimitives.WriteUInt64BigEndian(a.AsSpan(HeaderSize, 8), index);
        a[^1] = isFinal ? (byte)1 : (byte)0;
        return a;
    }

    /// <summary>SHA-256 (hex thường) của cả luồng.</summary>
    public static async Task<string> Sha256HexAsync(Stream s, CancellationToken ct = default) => Convert.ToHexStringLower(await SHA256.HashDataAsync(s, ct));

    /// <summary>So hai chuỗi hex mã kiểm trong thời gian không đổi.</summary>
    public static bool SameHash(string a, string b) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(a.ToLowerInvariant()), Encoding.ASCII.GetBytes(b.ToLowerInvariant()));
}
