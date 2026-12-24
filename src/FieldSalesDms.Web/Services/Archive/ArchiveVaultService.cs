using System.Security.Cryptography;
using System.Text;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Archive;

/// <summary>
/// Kho lưu trữ có khóa (BR-166). Trưởng phòng tạo kho một lần và nhận khóa khôi phục để in, cất giữ (câu hỏi mở 3 của kế hoạch M7b);
/// máy chủ chỉ giữ mã băm PBKDF2 của khóa khôi phục và khóa riêng RSA đã mã hóa bằng khóa sinh từ nó.
/// </summary>
public class ArchiveVaultService(AppDbContext db, IClock clock)
{
    public const string AlreadyCreated = "Kho đã được tạo.";
    private static readonly byte[] PrivateKeyAad = "BSVAULT1"u8.ToArray();

    /// <summary>Thấy kho có khóa: Trưởng phòng và Tổng hợp có quyền mở kho lưu trữ, thấy cả phòng (BR-165). Giám sát, chuyên viên không thấy.</summary>
    public static bool CanSee(UserScope s) => s.Role is AppRoles.Admin or AppRoles.Analyst && s.AllBranches && s.Can(Perm.ArchiveOpen);

    public static bool CanCreate(UserScope s) => s.Role == AppRoles.Admin && CanSee(s);

    public Task<bool> ExistsAsync(CancellationToken ct = default) => db.ArchiveVaults.AnyAsync(ct);

    public Task<ArchiveVault?> GetAsync(CancellationToken ct = default) => db.ArchiveVaults.AsNoTracking().FirstOrDefaultAsync(ct);

    /// <summary>Tạo kho; trả khóa khôi phục (24 ký tự, chưa gạch) đúng một lần để in. Không lưu khóa ở đâu cả.</summary>
    public async Task<(string? RecoveryKey, string? Error)> CreateAsync(UserScope s, CancellationToken ct = default)
    {
        if (!CanCreate(s)) throw new ForbiddenException("Chỉ Trưởng phòng tạo kho lưu trữ có khóa.");
        if (await db.ArchiveVaults.AnyAsync(ct)) return (null, AlreadyCreated);

        var key = RecoveryKey.Generate();
        using var rsa = RSA.Create(3072);
        var pkcs8 = rsa.ExportPkcs8PrivateKey();
        var (hashSalt, keySalt, nonce) = (RandomNumberGenerator.GetBytes(ArchiveCrypto.SaltSize), RandomNumberGenerator.GetBytes(ArchiveCrypto.SaltSize), RandomNumberGenerator.GetBytes(ArchiveCrypto.NonceSize));
        var kek = ArchiveCrypto.DeriveKey(key, keySalt);
        try
        {
            db.ArchiveVaults.Add(new ArchiveVault
            {
                RecoveryKeyHash = Hash(key, hashSalt, ArchiveCrypto.Iterations), RecoveryHashSalt = hashSalt,
                PublicKey = rsa.ExportSubjectPublicKeyInfo(),
                EncryptedPrivateKey = ArchiveCrypto.Seal(kek, nonce, pkcs8, PrivateKeyAad), PrivateKeySalt = keySalt, PrivateKeyNonce = nonce,
                KdfIterations = ArchiveCrypto.Iterations, CreatedAtUtc = clock.UtcNow, CreatedById = s.UserId,
            });
            db.ArchiveAccesses.Add(new ArchiveAccess { UserId = s.UserId, AtUtc = clock.UtcNow, Kind = ArchiveAccessKind.CreateVault, Success = true });
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return (null, AlreadyCreated);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(kek);
            CryptographicOperations.ZeroMemory(pkcs8);
        }
        return (key, null);
    }

    /// <summary>Bọc khóa dữ liệu của một gói bằng khóa công khai của kho (RSA-OAEP-SHA256).</summary>
    public static byte[] WrapForRecovery(ArchiveVault vault, byte[] dek)
    {
        using var rsa = RSA.Create();
        rsa.ImportSubjectPublicKeyInfo(vault.PublicKey, out _);
        return rsa.Encrypt(dek, RSAEncryptionPadding.OaepSHA256);
    }

    /// <summary>Mở khóa dữ liệu bằng khóa khôi phục. Sai khóa → ArchiveAccessDeniedException. Mã băm so trong thời gian không đổi.</summary>
    public async Task<byte[]> UnwrapWithRecoveryAsync(string recoveryKey, byte[] wrapped, CancellationToken ct = default)
    {
        var vault = await GetAsync(ct) ?? throw new ArchiveAccessDeniedException("Chưa tạo kho lưu trữ.");
        if (!RecoveryKey.TryNormalize(recoveryKey, out var key)) throw new ArchiveAccessDeniedException("Khóa khôi phục không đúng.");
        var hash = Hash(key, vault.RecoveryHashSalt, vault.KdfIterations);
        if (!CryptographicOperations.FixedTimeEquals(hash, vault.RecoveryKeyHash)) throw new ArchiveAccessDeniedException("Khóa khôi phục không đúng.");

        var kek = ArchiveCrypto.DeriveKey(key, vault.PrivateKeySalt, vault.KdfIterations);
        byte[]? pkcs8 = null;
        try
        {
            pkcs8 = ArchiveCrypto.Open(kek, vault.PrivateKeyNonce, vault.EncryptedPrivateKey, PrivateKeyAad);
            using var rsa = RSA.Create();
            rsa.ImportPkcs8PrivateKey(pkcs8, out _);
            return rsa.Decrypt(wrapped, RSAEncryptionPadding.OaepSHA256);
        }
        catch (CryptographicException) { throw new ArchiveAccessDeniedException("Khóa khôi phục không đúng."); }
        finally
        {
            CryptographicOperations.ZeroMemory(kek);
            if (pkcs8 is not null) CryptographicOperations.ZeroMemory(pkcs8);
        }
    }

    private static byte[] Hash(string key, byte[] salt, int iterations) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(key), salt, iterations, HashAlgorithmName.SHA256, 32);
}
