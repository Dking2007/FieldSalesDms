using System.Security.Cryptography;
using FieldSalesDms.Web.Services.Archive;

namespace FieldSalesDms.Tests.Archive;

/// <summary>Định dạng tệp gói AES-256-GCM theo khối (BR-164): sửa byte, cắt, đảo khối đều bị phát hiện. Không cần CSDL.</summary>
public class ArchiveCryptoTests
{
    private const int Chunk = ArchiveCrypto.DefaultChunkSize, Record = Chunk + ArchiveCrypto.TagSize;

    private static async Task<byte[]> EncryptAsync(byte[] plain, byte[] dek, Guid g)
    {
        using var cipher = new MemoryStream();
        await ArchiveCrypto.EncryptAsync(new MemoryStream(plain), cipher, dek, g);
        return cipher.ToArray();
    }

    private static async Task<byte[]> DecryptAsync(byte[] cipher, byte[] dek, Guid g)
    {
        using var plain = new MemoryStream();
        await ArchiveCrypto.DecryptAsync(new MemoryStream(cipher), plain, dek, g);
        return plain.ToArray();
    }

    [Fact]
    public async Task BR164_roundtrip_multi_chunk()
    {
        var (plain, dek, g) = (RandomNumberGenerator.GetBytes(Chunk * 7 / 2), ArchiveCrypto.NewDek(), Guid.NewGuid());
        var cipher = await EncryptAsync(plain, dek, g);
        Assert.Equal(ArchiveCrypto.HeaderSize + plain.Length + 4 * ArchiveCrypto.TagSize, cipher.Length);
        Assert.Equal(plain, await DecryptAsync(cipher, dek, g));
        // Bản rõ đúng bội số khối: khối cuối là khối đầy, không thêm khối rỗng
        var exact = RandomNumberGenerator.GetBytes(Chunk * 2);
        var c2 = await EncryptAsync(exact, dek, g);
        Assert.Equal(ArchiveCrypto.HeaderSize + 2 * Record, c2.Length);
        Assert.Equal(exact, await DecryptAsync(c2, dek, g));
    }

    [Fact]
    public async Task BR164_empty_plaintext_roundtrip()
    {
        var (dek, g) = (ArchiveCrypto.NewDek(), Guid.NewGuid());
        var cipher = await EncryptAsync([], dek, g);
        Assert.Equal(ArchiveCrypto.HeaderSize + ArchiveCrypto.TagSize, cipher.Length);
        Assert.Empty(await DecryptAsync(cipher, dek, g));
        await Assert.ThrowsAsync<ArchiveTamperedException>(() => DecryptAsync(cipher[..ArchiveCrypto.HeaderSize], dek, g));
    }

    [Fact]
    public async Task BR164_flipped_byte_detected()
    {
        var (plain, dek, g) = (RandomNumberGenerator.GetBytes(Chunk * 2 + 100), ArchiveCrypto.NewDek(), Guid.NewGuid());
        var cipher = await EncryptAsync(plain, dek, g);
        foreach (var at in new[] { 3, 20, ArchiveCrypto.HeaderSize + 10, ArchiveCrypto.HeaderSize + Record + 5, cipher.Length - 1 })
        {
            var bad = (byte[])cipher.Clone();
            bad[at] ^= 0x01;
            await Assert.ThrowsAsync<ArchiveTamperedException>(() => DecryptAsync(bad, dek, g));
        }
    }

    [Fact]
    public async Task BR164_truncated_file_detected()
    {
        var (plain, dek, g) = (RandomNumberGenerator.GetBytes(Chunk * 2 + 100), ArchiveCrypto.NewDek(), Guid.NewGuid());
        var cipher = await EncryptAsync(plain, dek, g);
        // Bỏ cả khối cuối: khối còn lại cuối cùng được mã hóa với cờ "không phải khối cuối"
        await Assert.ThrowsAsync<ArchiveTamperedException>(() => DecryptAsync(cipher[..(ArchiveCrypto.HeaderSize + 2 * Record)], dek, g));
        await Assert.ThrowsAsync<ArchiveTamperedException>(() => DecryptAsync(cipher[..^7], dek, g));
        await Assert.ThrowsAsync<ArchiveTamperedException>(() => DecryptAsync(cipher[..10], dek, g));
    }

    [Fact]
    public async Task BR164_swapped_chunks_detected()
    {
        var (plain, dek, g) = (RandomNumberGenerator.GetBytes(Chunk * 2 + 100), ArchiveCrypto.NewDek(), Guid.NewGuid());
        var cipher = await EncryptAsync(plain, dek, g);
        var swapped = (byte[])cipher.Clone();
        cipher.AsSpan(ArchiveCrypto.HeaderSize, Record).CopyTo(swapped.AsSpan(ArchiveCrypto.HeaderSize + Record));
        cipher.AsSpan(ArchiveCrypto.HeaderSize + Record, Record).CopyTo(swapped.AsSpan(ArchiveCrypto.HeaderSize));
        await Assert.ThrowsAsync<ArchiveTamperedException>(() => DecryptAsync(swapped, dek, g));
        // Tệp của gói khác (khác mã gói) cũng không giải được
        await Assert.ThrowsAsync<ArchiveTamperedException>(() => DecryptAsync(cipher, dek, Guid.NewGuid()));
        await Assert.ThrowsAsync<ArchiveTamperedException>(() => DecryptAsync(cipher, ArchiveCrypto.NewDek(), g));
    }

    [Fact]
    public void BR164_wrong_password_cannot_unwrap_dek()
    {
        var (dek, salt, g) = (ArchiveCrypto.NewDek(), RandomNumberGenerator.GetBytes(16), Guid.NewGuid());
        var (wrapped, nonce) = ArchiveCrypto.WrapDek(dek, "mật khẩu đúng 2026", salt, g);
        Assert.Throws<ArchiveAccessDeniedException>(() => ArchiveCrypto.UnwrapDek(wrapped, nonce, "mật khẩu sai 2026", salt, g));
        Assert.Throws<ArchiveAccessDeniedException>(() => ArchiveCrypto.UnwrapDek(wrapped, nonce, "mật khẩu đúng 2026", salt, Guid.NewGuid()));
        Assert.Equal(dek, ArchiveCrypto.UnwrapDek(wrapped, nonce, "mật khẩu đúng 2026", salt, g));
        // Chữ có dấu gõ kiểu tổ hợp (NFD) vẫn đúng mật khẩu
        Assert.Equal(dek, ArchiveCrypto.UnwrapDek(wrapped, nonce, "mật khẩu đúng 2026".Normalize(System.Text.NormalizationForm.FormD), salt, g));
    }
}
