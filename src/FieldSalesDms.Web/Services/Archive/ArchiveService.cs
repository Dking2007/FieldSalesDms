using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using ICSharpCode.SharpZipLib.Zip;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace FieldSalesDms.Web.Services.Archive;

public enum ArchivePackageState { Intact, Changed, Superseded }

public sealed record ArchivePackageRow(int Id, string Name, PeriodKey Key, int? BranchId, string Scope, long SizeBytes, string CipherSha256, ArchivePackageState State,
    DateTime SealedAtUtc, string SealedBy, DateTime? LockedUntilUtc, DateTime? PasswordChangedAt)
{
    /// <summary>Mã kiểm rút gọn: 4 ký tự đầu … 4 ký tự cuối.</summary>
    public string ShortHash => CipherSha256.Length < 8 ? CipherSha256 : $"{CipherSha256[..4]}…{CipherSha256[^4..]}";
}

public sealed record ArchiveFile(string Name, long Bytes, string Sha256, bool Ok)
{
    public bool IsImage => Path.GetExtension(Name).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".webp";
    public bool IsSheet => Path.GetExtension(Name).Equals(".xlsx", StringComparison.OrdinalIgnoreCase);
}

/// <summary>Nội dung gói đang mở: danh sách tệp theo manifest.json, mỗi tệp đối chiếu SHA-256 với manifest.</summary>
public sealed record ArchiveSession(int PackageId, string Name, string Label, IReadOnlyList<ArchiveFile> Files)
{
    public bool AllOk => Files.All(f => f.Ok);
}

/// <summary>
/// Niêm phong, mở, đổi mật khẩu, khóa sau 5 lần sai, khôi phục (BR-164..166) bằng System.Security.Cryptography (ArchiveCrypto);
/// tải ra ngoài dạng ZIP mã hóa AES-256 bằng SharpZipLib (BR-167).
/// Máy chủ không lưu mật khẩu, không ghi khóa giải mã xuống đĩa; nội dung giải mã chỉ nằm trong bộ nhớ.
/// Mở xong, khóa dữ liệu giữ trong bộ nhớ 10 phút cho (người dùng, gói) để xem nhiều tệp không phải nhập lại (câu hỏi mở 5).
/// </summary>
public class ArchiveService(AppDbContext db, PeriodBundleBuilder bundles, ArchiveVaultService vaults, IOptions<StorageOptions> storage, IWebHostEnvironment env,
    IClock clock, IMemoryCache cache)
{
    public const int MinPasswordLength = 10;
    /// <summary>Gói lớn hơn thì không niêm phong được, vì mở gói giải mã cả gói vào bộ nhớ.</summary>
    public const long MaxBytes = 256L * 1024 * 1024;
    public static readonly TimeSpan SessionFor = TimeSpan.FromMinutes(10);
    public const string PasswordTooShort = "Mật khẩu phải có ít nhất 10 ký tự.";
    public const string ExportNeedsOpen = "Hãy mở gói bằng mật khẩu trước khi tải.";
    private const string Tampered = "Tệp gói đã bị thay đổi hoặc bị hỏng, không mở được.";

    public static bool CanSee(UserScope s) => ArchiveVaultService.CanSee(s);
    /// <summary>Chỉ Tổng hợp niêm phong và đổi mật khẩu (BR-165).</summary>
    public static bool CanSeal(UserScope s) => s.Role == AppRoles.Analyst && CanSee(s);
    public static bool CanOpen(UserScope s) => CanSee(s);
    /// <summary>Trưởng phòng giữ khóa khôi phục nên khôi phục (câu hỏi mở 4).</summary>
    public static bool CanRecover(UserScope s) => s.Role == AppRoles.Admin && CanSee(s);

    private string Root => storage.Value.ArchiveRoot(env.ContentRootPath);

    public static PeriodKey KeyOf(ArchivePackage p) => p.PeriodKind switch
    {
        ArchivePeriodKind.Month => PeriodKey.OfMonth(p.PeriodStart.Year, p.PeriodStart.Month),
        ArchivePeriodKind.Quarter => new PeriodKey(PeriodLevel.Quarter, p.PeriodStart.Year, (p.PeriodStart.Month - 1) / 3 + 1),
        _ => new PeriodKey(PeriodLevel.Year, p.PeriodStart.Year),
    };

    public static string NameOf(PeriodKey key, string? branchName) =>
        $"LuuTru_{key}" + (string.IsNullOrWhiteSpace(branchName) ? "" : "_" + new string(branchName.Where(char.IsLetterOrDigit).ToArray()));

    private static (ArchivePeriodKind Kind, DateOnly Start)? KindOf(PeriodKey key) => key.Level switch
    {
        PeriodLevel.Month => (ArchivePeriodKind.Month, new DateOnly(key.Year, key.Month!.Value, 1)),
        PeriodLevel.Quarter => (ArchivePeriodKind.Quarter, new DateOnly(key.Year, key.Quarter!.Value * 3 - 2, 1)),
        PeriodLevel.Year => (ArchivePeriodKind.Year, new DateOnly(key.Year, 1, 1)),
        _ => null,
    };

    private IQueryable<ArchivePackage> Active(PeriodKey key, int? branchId)
    {
        var (kind, start) = KindOf(key) ?? (ArchivePeriodKind.Month, DateOnly.MinValue);
        return db.ArchivePackages.Where(p => p.SupersededAtUtc == null && p.PeriodKind == kind && p.PeriodStart == start && p.BranchId == branchId);
    }

    /// <summary>Kỳ đã có gói đang hiệu lực thì A29 không còn nút tải zip thường (câu hỏi mở 10, BR-167).</summary>
    public Task<bool> HasActivePackageAsync(PeriodKey key, int? branchId, CancellationToken ct = default) =>
        KindOf(key) is null ? Task.FromResult(false) : Active(key, branchId).AnyAsync(ct);

    public async Task<IReadOnlyList<ArchivePackageRow>> ListAsync(UserScope s, CancellationToken ct = default)
    {
        if (!CanSee(s)) return [];
        var rows = await db.ArchivePackages.AsNoTracking().OrderByDescending(p => p.PeriodStart).ThenBy(p => p.PeriodKind).ThenByDescending(p => p.CreatedAtUtc)
            .Select(p => new { P = p, Branch = p.Branch != null ? p.Branch.Name : null, By = p.CreatedBy != null ? p.CreatedBy.FullName : "" }).ToListAsync(ct);
        return rows.Select(r =>
        {
            var key = KeyOf(r.P);
            var state = !r.P.IntegrityOk ? ArchivePackageState.Changed : r.P.SupersededAtUtc is not null ? ArchivePackageState.Superseded : ArchivePackageState.Intact;
            return new ArchivePackageRow(r.P.Id, NameOf(key, r.Branch), key, r.P.BranchId, r.Branch ?? "Toàn phòng", r.P.SizeBytes, r.P.CipherSha256, state,
                r.P.CreatedAtUtc, r.By, r.P.LockedUntil > clock.UtcNow ? r.P.LockedUntil : null, r.P.PasswordChangedAt);
        }).ToList();
    }

    /// <summary>Các kỳ niêm phong được: tháng đã chốt, quý đủ 3 tháng đã chốt, năm đủ 12 tháng; mới nhất trước.</summary>
    public async Task<IReadOnlyList<PeriodKey>> SealablePeriodsAsync(CancellationToken ct = default)
    {
        var closed = (await db.MonthCloses.AsNoTracking().Where(c => c.Status == MonthCloseStatus.Closed).Select(c => new { c.Year, c.Month }).ToListAsync(ct))
            .Select(c => (c.Year, c.Month)).ToHashSet();
        var list = new List<PeriodKey>();
        foreach (var y in closed.Select(c => c.Year).Distinct().OrderDescending())
        {
            if (Enumerable.Range(1, 12).All(m => closed.Contains((y, m)))) list.Add(new PeriodKey(PeriodLevel.Year, y));
            for (var q = 4; q >= 1; q--)
            {
                if (Enumerable.Range(q * 3 - 2, 3).All(m => closed.Contains((y, m)))) list.Add(new PeriodKey(PeriodLevel.Quarter, y, q));
                for (var m = q * 3; m > q * 3 - 3; m--)
                    if (closed.Contains((y, m))) list.Add(PeriodKey.OfMonth(y, m));
            }
        }
        return list;
    }

    public async Task<(ArchivePackage? Package, string? Error)> SealAsync(UserScope s, PeriodKey key, int? branchId, string password, CancellationToken ct = default)
    {
        if (!CanSeal(s)) throw new ForbiddenException("Chỉ Bộ phận tổng hợp niêm phong gói lưu trữ.");
        if (KindOf(key) is not { } period) return (null, "Chỉ niêm phong được tháng, quý hoặc năm.");
        var (kind, start) = period;
        if ((password ?? "").Length < MinPasswordLength) return (null, PasswordTooShort);
        var vault = await vaults.GetAsync(ct);
        if (vault is null) return (null, "Trưởng phòng chưa tạo kho lưu trữ có khóa.");

        var months = key.Months.Select(m => m.Year * 100 + m.Month).ToList();
        var closed = await db.MonthCloses.AsNoTracking().CountAsync(c => c.Status == MonthCloseStatus.Closed && months.Contains(c.Year * 100 + c.Month), ct);
        if (closed < months.Count)
            return (null, key.Level == PeriodLevel.Month ? "Tháng này chưa chốt sổ, chưa niêm phong được." : $"{key.Label} chưa chốt sổ đủ {months.Count} tháng, chưa niêm phong được.");
        string? branchName = null;
        if (branchId is { } b && (branchName = await db.Branches.AsNoTracking().Where(x => x.Id == b).Select(x => x.Name).FirstOrDefaultAsync(ct)) is null)
            return (null, "Không tìm thấy phân hiệu.");
        if (await Active(key, branchId).AnyAsync(ct)) return (null, "Kỳ này đã có gói lưu trữ đang hiệu lực.");

        using var plain = new MemoryStream();
        var fileCount = await bundles.WriteZipAsync(s, key, branchId, plain, ct);
        if (plain.Length > MaxBytes) return (null, "Gói quá lớn (trên 256 MB). Hãy niêm phong theo tháng hoặc theo phân hiệu.");
        plain.Position = 0;
        var contentSha = await ArchiveCrypto.Sha256HexAsync(plain, ct);
        plain.Position = 0;

        var guid = Guid.NewGuid();
        var relative = Path.Combine(key.Year.ToString("0000"), guid.ToString("N") + ".bsarch");
        var path = Path.Combine(Root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var dek = ArchiveCrypto.NewDek();
        try
        {
            byte[] prefix;
            await using (var file = new FileStream(path + ".part", FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
                prefix = await ArchiveCrypto.EncryptAsync(plain, file, dek, guid, ct);
            File.Move(path + ".part", path);
            string cipherSha;
            await using (var file = File.OpenRead(path)) cipherSha = await ArchiveCrypto.Sha256HexAsync(file, ct);

            var salt = RandomNumberGenerator.GetBytes(ArchiveCrypto.SaltSize);
            var (wrapped, wrapNonce) = ArchiveCrypto.WrapDek(dek, password!, salt, guid);
            var now = clock.UtcNow;
            var package = new ArchivePackage
            {
                PackageGuid = guid, PeriodKind = kind, PeriodStart = start, BranchId = branchId, FilePath = relative,
                Salt = salt, KdfIterations = ArchiveCrypto.Iterations, Nonce = prefix, WrappedDek = wrapped, WrapNonce = wrapNonce,
                RecoveryWrappedDek = ArchiveVaultService.WrapForRecovery(vault, dek),
                ContentSha256 = contentSha, CipherSha256 = cipherSha, SizeBytes = new FileInfo(path).Length, FileCount = fileCount,
                CreatedById = s.UserId, CreatedAtUtc = now, IntegrityOk = true, LastIntegrityCheckUtc = now,
            };
            db.ArchivePackages.Add(package);
            await db.SaveChangesAsync(ct);
            await LogAsync(s, package.Id, ArchiveAccessKind.Seal, true, ct);
            return (package, null);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            File.Delete(path);
            return (null, "Kỳ này đã có gói lưu trữ đang hiệu lực.");
        }
        catch
        {
            File.Delete(path + ".part");
            File.Delete(path);
            throw;
        }
        finally { CryptographicOperations.ZeroMemory(dek); }
    }

    /// <summary>Mở gói bằng mật khẩu (Trưởng phòng, Tổng hợp). Sai 5 lần liên tiếp → khóa 15 phút (BR-165). Mỗi lần mở ghi nhật ký.</summary>
    public async Task<(ArchiveSession? Session, string? Error)> OpenAsync(UserScope s, int packageId, string password, CancellationToken ct = default)
    {
        if (!CanOpen(s)) throw new ForbiddenException("Bạn không có quyền mở kho lưu trữ có khóa.");
        var p = await db.ArchivePackages.AsNoTracking().Include(x => x.Branch).FirstOrDefaultAsync(x => x.Id == packageId, ct);
        if (p is null) return (null, "Không tìm thấy gói lưu trữ.");
        if (LockedMessage(p) is { } locked) return (null, locked);

        byte[] dek;
        try { dek = ArchiveCrypto.UnwrapDek(p.WrappedDek, p.WrapNonce, password ?? "", p.Salt, p.PackageGuid, p.KdfIterations); }
        catch (ArchiveAccessDeniedException) { return (null, await FailAsync(s, p.Id, ct)); }

        try
        {
            using var plain = await DecryptAsync(p, dek, ct);
            var session = Read(p, plain);
            await db.ArchivePackages.Where(x => x.Id == p.Id && (x.FailedAttempts != 0 || x.LockedUntil != null))
                .ExecuteUpdateAsync(u => u.SetProperty(x => x.FailedAttempts, 0).SetProperty(x => x.LockedUntil, (DateTime?)null), ct);
            Remember(s.UserId, p.Id, dek);
            await LogAsync(s, p.Id, ArchiveAccessKind.Open, true, ct);
            return (session, null);
        }
        catch (ArchiveTamperedException)
        {
            await LogAsync(s, p.Id, ArchiveAccessKind.Open, false, ct);
            return (null, Tampered);
        }
        finally { CryptographicOperations.ZeroMemory(dek); }
    }

    /// <summary>Gói người này vừa mở (khóa còn trong bộ nhớ). Hết 10 phút hoặc đã đóng → null, phải nhập lại mật khẩu.</summary>
    public async Task<ArchiveSession?> GetSessionAsync(UserScope s, int packageId, CancellationToken ct = default) => await WithOpenAsync(s, packageId, (p, plain) => Read(p, plain), ct);

    /// <summary>Một tệp trong gói đang mở (để xem trong phần mềm). Không có tệp hoặc gói chưa mở → null.</summary>
    public Task<byte[]?> ReadFileAsync(UserScope s, int packageId, string name, CancellationToken ct = default) =>
        WithOpenAsync(s, packageId, (_, plain) =>
        {
            using var zip = new ZipArchive(plain, ZipArchiveMode.Read, leaveOpen: true);
            var e = zip.GetEntry(name);
            if (e is null || e.Length > MaxBytes) return null;
            using var es = e.Open();
            using var ms = new MemoryStream();
            es.CopyTo(ms);
            return ms.ToArray();
        }, ct);

    /// <summary>
    /// Tải gói ra ngoài dạng ZIP mã hóa AES-256 (chuẩn WinZip AE-2, mở bằng 7-Zip / WinRAR) với mật khẩu riêng của tệp ZIP (BR-167).
    /// Gói phải đang mở bởi chính người này (khóa còn trong bộ nhớ, câu hỏi mở 5) và không bị tạm khóa; mỗi lần tải ghi nhật ký.
    /// Nội dung giải mã chỉ nằm trong bộ nhớ; <paramref name="output"/> chỉ nhận bản đã mã hóa. Trả tên tệp gợi ý hoặc lỗi.
    /// </summary>
    public async Task<(string? FileName, string? Error)> ExportAsync(UserScope s, int packageId, string zipPassword, Stream output, CancellationToken ct = default)
    {
        if (!CanOpen(s)) throw new ForbiddenException("Bạn không có quyền tải gói lưu trữ.");
        if (!cache.TryGetValue(CacheKey(s.UserId), out OpenKey? held) || held is null || held.PackageId != packageId) return (null, ExportNeedsOpen);
        if ((zipPassword ?? "").Length < MinPasswordLength) return (null, PasswordTooShort);
        var p = await db.ArchivePackages.AsNoTracking().Include(x => x.Branch).FirstOrDefaultAsync(x => x.Id == packageId, ct);
        if (p is null) return (null, "Không tìm thấy gói lưu trữ.");
        if (LockedMessage(p) is { } locked) return (null, locked);

        var dek = held.Copy();
        try
        {
            using var plain = await DecryptAsync(p, dek, ct);
            await WriteAesZipAsync(plain, output, zipPassword!.Normalize(NormalizationForm.FormC), ct);
        }
        catch (ArchiveTamperedException)
        {
            await LogAsync(s, p.Id, ArchiveAccessKind.Download, false, ct);
            return (null, Tampered);
        }
        finally { CryptographicOperations.ZeroMemory(dek); }
        await LogAsync(s, p.Id, ArchiveAccessKind.Download, true, ct);
        return (NameOf(KeyOf(p), p.Branch?.Name) + ".zip", null);
    }

    /// <summary>Chép từng tệp của gói (kể cả manifest.json) sang ZIP mới, mỗi tệp mã hóa AES-256. Tên tệp trong ZIP không mã hóa (đúng chuẩn).</summary>
    private static async Task WriteAesZipAsync(Stream plain, Stream output, string password, CancellationToken ct)
    {
        try
        {
            using var source = new System.IO.Compression.ZipArchive(plain, ZipArchiveMode.Read, leaveOpen: true);
            await using var zip = new ZipOutputStream(output) { IsStreamOwner = false, Password = password };
            zip.SetLevel(6);
            foreach (var e in source.Entries.Where(e => !e.FullName.EndsWith('/')).OrderBy(e => e.FullName, StringComparer.Ordinal))
            {
                await zip.PutNextEntryAsync(new ZipEntry(ZipEntry.CleanName(e.FullName)) { DateTime = e.LastWriteTime.DateTime, AESKeySize = 256 }, ct);
                await using (var es = e.Open()) await es.CopyToAsync(zip, ct);
                await zip.CloseEntryAsync(ct);
            }
            await zip.FinishAsync(ct);
        }
        catch (InvalidDataException) { throw new ArchiveTamperedException(Tampered); }
    }

    public void Close(UserScope s) => cache.Remove(CacheKey(s.UserId));

    /// <summary>Xóa khóa đang giữ của người dùng (đăng xuất).</summary>
    public static void Forget(IMemoryCache cache, Guid userId) => cache.Remove(CacheKey(userId));

    /// <summary>Đổi mật khẩu (chỉ Tổng hợp): chỉ bọc lại khóa dữ liệu, không viết lại tệp. Mật khẩu cũ hết tác dụng ngay.</summary>
    public async Task<string?> ChangePasswordAsync(UserScope s, int packageId, string oldPassword, string newPassword, CancellationToken ct = default)
    {
        if (!CanSeal(s)) throw new ForbiddenException("Chỉ Bộ phận tổng hợp đổi mật khẩu gói lưu trữ.");
        var p = await db.ArchivePackages.FirstOrDefaultAsync(x => x.Id == packageId, ct);
        if (p is null) return "Không tìm thấy gói lưu trữ.";
        if (LockedMessage(p) is { } locked) return locked;
        if ((newPassword ?? "").Length < MinPasswordLength) return PasswordTooShort;
        byte[] dek;
        try { dek = ArchiveCrypto.UnwrapDek(p.WrappedDek, p.WrapNonce, oldPassword ?? "", p.Salt, p.PackageGuid, p.KdfIterations); }
        catch (ArchiveAccessDeniedException) { return await FailAsync(s, p.Id, ct); }
        try { Rewrap(p, dek, newPassword!); }
        finally { CryptographicOperations.ZeroMemory(dek); }
        await db.SaveChangesAsync(ct);
        await LogAsync(s, p.Id, ArchiveAccessKind.ChangePassword, true, ct);
        return null;
    }

    /// <summary>Quên mật khẩu: Trưởng phòng nhập khóa khôi phục và đặt mật khẩu mới (BR-166). Không bị chặn bởi khóa 15 phút; xong thì bỏ khóa.</summary>
    public async Task<string?> RecoverAsync(UserScope s, int packageId, string recoveryKey, string newPassword, CancellationToken ct = default)
    {
        if (!CanRecover(s)) throw new ForbiddenException("Chỉ Trưởng phòng dùng khóa khôi phục.");
        var p = await db.ArchivePackages.FirstOrDefaultAsync(x => x.Id == packageId, ct);
        if (p is null) return "Không tìm thấy gói lưu trữ.";
        if ((newPassword ?? "").Length < MinPasswordLength) return PasswordTooShort;
        byte[] dek;
        try { dek = await vaults.UnwrapWithRecoveryAsync(recoveryKey ?? "", p.RecoveryWrappedDek, ct); }
        catch (ArchiveAccessDeniedException e)
        {
            await LogAsync(s, p.Id, ArchiveAccessKind.Recover, false, ct);
            return e.Message;
        }
        try { Rewrap(p, dek, newPassword!); }
        finally { CryptographicOperations.ZeroMemory(dek); }
        p.LockedUntil = null;
        await db.SaveChangesAsync(ct);
        await LogAsync(s, p.Id, ArchiveAccessKind.Recover, true, ct);
        return null;
    }

    /// <summary>Kiểm mã kiểm của mọi tệp gói (không cần mật khẩu). Trả số gói bị thay đổi hoặc mất tệp.</summary>
    public async Task<int> VerifyIntegrityAsync(CancellationToken ct = default)
    {
        var bad = 0;
        foreach (var p in await db.ArchivePackages.ToListAsync(ct))
        {
            var path = Resolve(p);
            var ok = false;
            if (path is not null)
                await using (var f = File.OpenRead(path)) ok = ArchiveCrypto.SameHash(await ArchiveCrypto.Sha256HexAsync(f, ct), p.CipherSha256);
            p.IntegrityOk = ok;
            p.LastIntegrityCheckUtc = clock.UtcNow;
            if (!ok) bad++;
        }
        await db.SaveChangesAsync(ct);
        return bad;
    }

    private void Rewrap(ArchivePackage p, byte[] dek, string newPassword)
    {
        var salt = RandomNumberGenerator.GetBytes(ArchiveCrypto.SaltSize);
        (p.WrappedDek, p.WrapNonce) = ArchiveCrypto.WrapDek(dek, newPassword, salt, p.PackageGuid);
        (p.Salt, p.KdfIterations, p.PasswordChangedAt, p.FailedAttempts) = (salt, ArchiveCrypto.Iterations, clock.UtcNow, 0);
    }

    private string? LockedMessage(ArchivePackage p) =>
        p.LockedUntil is { } until && until > clock.UtcNow ? $"Gói đang tạm khóa đến {clock.ToLocal(until):HH:mm}." : null;

    /// <summary>Tăng số lần sai trong một câu UPDATE (không mất lượt khi hai người nhập cùng lúc); lần thứ 5 khóa 15 phút và đếm lại từ 0.</summary>
    private async Task<string> FailAsync(UserScope s, int packageId, CancellationToken ct)
    {
        var lockAt = clock.UtcNow + ArchivePackage.LockFor;
        const int max = ArchivePackage.MaxFailedAttempts;
        await db.ArchivePackages.Where(x => x.Id == packageId).ExecuteUpdateAsync(u => u
            .SetProperty(x => x.LockedUntil, x => x.FailedAttempts + 1 >= max ? lockAt : x.LockedUntil)
            .SetProperty(x => x.FailedAttempts, x => x.FailedAttempts + 1 >= max ? 0 : x.FailedAttempts + 1), ct);
        var now = await db.ArchivePackages.AsNoTracking().Where(x => x.Id == packageId).Select(x => new { x.FailedAttempts, x.LockedUntil }).SingleAsync(ct);
        await LogAsync(s, packageId, ArchiveAccessKind.FailedAttempt, false, ct);
        return now.LockedUntil is { } until && until > clock.UtcNow
            ? $"Sai mật khẩu {max} lần. Gói tạm khóa đến {clock.ToLocal(until):HH:mm}."
            : $"Sai mật khẩu. Còn {max - now.FailedAttempts} lần thử trước khi gói tạm khóa 15 phút.";
    }

    private async Task LogAsync(UserScope s, int? packageId, ArchiveAccessKind kind, bool success, CancellationToken ct)
    {
        db.ArchiveAccesses.Add(new ArchiveAccess { PackageId = packageId, UserId = s.UserId, AtUtc = clock.UtcNow, Kind = kind, Success = success });
        await db.SaveChangesAsync(ct);
    }

    private string? Resolve(ArchivePackage p)
    {
        var path = Path.GetFullPath(Path.Combine(Root, p.FilePath));
        return path.StartsWith(Root + Path.DirectorySeparatorChar) && File.Exists(path) ? path : null;
    }

    private async Task<MemoryStream> DecryptAsync(ArchivePackage p, byte[] dek, CancellationToken ct)
    {
        var path = Resolve(p) ?? throw new ArchiveTamperedException(Tampered);
        var plain = new MemoryStream();
        try
        {
            await using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous))
            {
                if (f.Length > MaxBytes * 2) throw new ArchiveTamperedException(Tampered);
                await ArchiveCrypto.DecryptAsync(f, plain, dek, p.PackageGuid, ct);
            }
            plain.Position = 0;
            if (!ArchiveCrypto.SameHash(await ArchiveCrypto.Sha256HexAsync(plain, ct), p.ContentSha256)) throw new ArchiveTamperedException(Tampered);
            plain.Position = 0;
            return plain;
        }
        catch
        {
            plain.Dispose();
            throw;
        }
    }

    private static ArchiveSession Read(ArchivePackage p, Stream plain)
    {
        try
        {
            using var zip = new ZipArchive(plain, ZipArchiveMode.Read, leaveOpen: true);
            var manifest = new Dictionary<string, string>();
            if (zip.GetEntry("manifest.json") is { } me)
            {
                using var ms = me.Open();
                using var doc = JsonDocument.Parse(ms);
                foreach (var f in doc.RootElement.GetProperty("files").EnumerateArray())
                    manifest[f.GetProperty("file").GetString() ?? ""] = f.GetProperty("sha256").GetString() ?? "";
            }
            var files = new List<ArchiveFile>();
            foreach (var e in zip.Entries.Where(e => e.FullName != "manifest.json").OrderBy(e => e.FullName, StringComparer.Ordinal))
            {
                using var es = e.Open();
                var sha = Convert.ToHexStringLower(SHA256.HashData(es));
                files.Add(new ArchiveFile(e.FullName, e.Length, sha, manifest.TryGetValue(e.FullName, out var m) && ArchiveCrypto.SameHash(m, sha)));
            }
            var key = KeyOf(p);
            return new ArchiveSession(p.Id, NameOf(key, p.Branch?.Name), key.Label + (p.Branch is { } b ? " · " + b.Name : " · Toàn phòng"), files);
        }
        catch (Exception e) when (e is InvalidDataException or JsonException or KeyNotFoundException)
        {
            throw new ArchiveTamperedException(Tampered);
        }
    }

    private async Task<T?> WithOpenAsync<T>(UserScope s, int packageId, Func<ArchivePackage, Stream, T?> read, CancellationToken ct) where T : class
    {
        if (!CanOpen(s) || !cache.TryGetValue(CacheKey(s.UserId), out OpenKey? held) || held is null || held.PackageId != packageId) return null;
        var p = await db.ArchivePackages.AsNoTracking().Include(x => x.Branch).FirstOrDefaultAsync(x => x.Id == packageId, ct);
        if (p is null) return null;
        var dek = held.Copy();
        try
        {
            using var plain = await DecryptAsync(p, dek, ct);
            return read(p, plain);
        }
        catch (ArchiveTamperedException) { return null; }
        finally { CryptographicOperations.ZeroMemory(dek); }
    }

    private void Remember(Guid userId, int packageId, byte[] dek)
    {
        var held = new OpenKey(packageId, (byte[])dek.Clone());
        cache.Set(CacheKey(userId), held, new MemoryCacheEntryOptions { AbsoluteExpirationRelativeToNow = SessionFor }
            .RegisterPostEvictionCallback((_, v, _, _) => (v as OpenKey)?.Wipe()));
    }

    private static string CacheKey(Guid userId) => "archive-open:" + userId.ToString("N");

    private sealed class OpenKey(int packageId, byte[] dek)
    {
        public int PackageId => packageId;
        public byte[] Copy() => (byte[])dek.Clone();
        public void Wipe() => CryptographicOperations.ZeroMemory(dek);
    }
}

/// <summary>Mở sổ một tháng (BR-76) → gói của tháng đó và gói quý, năm chứa tháng đó không còn là bản đang hiệu lực; vẫn mở được để đối chiếu.</summary>
public sealed class ArchiveReopenHandler(AppDbContext db, IClock clock) : IMonthClosedHandler
{
    public int Order => 10;

    public Task OnClosedAsync(int year, int month, CancellationToken ct) => Task.CompletedTask;

    public async Task OnReopenedAsync(int year, int month, CancellationToken ct)
    {
        var (m1, q1, y1) = (new DateOnly(year, month, 1), new DateOnly(year, (month - 1) / 3 * 3 + 1, 1), new DateOnly(year, 1, 1));
        var now = clock.UtcNow;
        await db.ArchivePackages.Where(p => p.SupersededAtUtc == null && (
                p.PeriodKind == ArchivePeriodKind.Month && p.PeriodStart == m1 ||
                p.PeriodKind == ArchivePeriodKind.Quarter && p.PeriodStart == q1 ||
                p.PeriodKind == ArchivePeriodKind.Year && p.PeriodStart == y1))
            .ExecuteUpdateAsync(u => u.SetProperty(p => p.SupersededAtUtc, now), ct);
    }
}
