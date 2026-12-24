using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public sealed record NoticeForRep(int Id, string Title, AnnouncementType Type, DateTime PublishedAtUtc, bool RequireAck, bool Viewed, bool Acknowledged);

/// <summary>
/// Thông báo (BR-80..82). Phía chuyên viên: thông báo đang hiện của phân hiệu mình, xem, xác nhận "Đã hiểu".
/// "Đang hiện" = đã đăng, giờ đăng đã tới, chưa hết hạn. "Đúng phân hiệu" = không chọn phân hiệu nào (toàn phòng) hoặc có phân hiệu của chuyên viên.
/// </summary>
public partial class AnnouncementService(AppDbContext db, ScopeService scope, UploadService uploads, IClock clock)
{
    public const string NotFound = "Không tìm thấy thông báo này.";

    /// <summary>Thông báo đang hiện gửi tới chuyên viên của phân hiệu branchId (null: chỉ thông báo toàn phòng).</summary>
    private IQueryable<Announcement> LiveFor(int? branchId)
    {
        var now = clock.UtcNow;
        return db.Announcements.Where(a => a.Status == AnnouncementStatus.Published && a.PublishedAtUtc <= now && (a.ExpiresAtUtc == null || a.ExpiresAtUtc > now)
            && (!a.Branches.Any() || a.Branches.Any(b => b.BranchId == branchId)));
    }

    private IQueryable<AnnouncementRead> ReadsOf(Guid userId) => db.AnnouncementReads.Where(r => r.UserId == userId);

    /// <summary>F10: chưa xem lên đầu, rồi mới đăng trước.</summary>
    public async Task<IReadOnlyList<NoticeForRep>> ListForRepAsync(UserScope s)
    {
        var reads = ReadsOf(s.UserId);
        var rows = await LiveFor(s.BranchId).AsNoTracking()
            .Select(a => new
            {
                a.Id, a.Title, a.Type, a.PublishedAtUtc, a.RequireAck,
                Read = reads.Where(r => r.AnnouncementId == a.Id).Select(r => new { r.AcknowledgedAtUtc }).FirstOrDefault(),
            }).ToListAsync();
        return rows.Select(x => new NoticeForRep(x.Id, x.Title, x.Type, x.PublishedAtUtc!.Value, x.RequireAck, x.Read is not null, x.Read?.AcknowledgedAtUtc is not null))
            .OrderBy(n => n.Viewed).ThenByDescending(n => n.PublishedAtUtc).ToList();
    }

    /// <summary>Số thông báo đang hiện chuyên viên chưa mở (dải "Thông báo mới" ở Hôm nay).</summary>
    public Task<int> UnviewedCountAsync(UserScope s)
    {
        var reads = ReadsOf(s.UserId);
        return LiveFor(s.BranchId).CountAsync(a => !reads.Any(r => r.AnnouncementId == a.Id));
    }

    /// <summary>Thông báo đang hiện của chuyên viên này, null nếu không có hoặc không gửi cho người này.</summary>
    public Task<Announcement?> GetForRepAsync(UserScope s, int id) => LiveFor(s.BranchId).AsNoTracking().FirstOrDefaultAsync(a => a.Id == id);

    public Task<AnnouncementRead?> ReadOfAsync(Guid userId, int id) => ReadsOf(userId).AsNoTracking().FirstOrDefaultAsync(r => r.AnnouncementId == id);

    /// <summary>BR-81: bắt buộc xác nhận, đang hiện, đúng phân hiệu, chưa bấm "Đã hiểu". Cũ trước.</summary>
    public async Task<IReadOnlyList<Announcement>> PendingAckAsync(UserScope s)
    {
        var acked = ReadsOf(s.UserId).Where(r => r.AcknowledgedAtUtc != null);
        return await LiveFor(s.BranchId).AsNoTracking().Where(a => a.RequireAck && !acked.Any(r => r.AnnouncementId == a.Id))
            .OrderBy(a => a.PublishedAtUtc).ThenBy(a => a.Id).ToListAsync();
    }

    public Task<bool> HasPendingAckAsync(UserScope s)
    {
        var acked = ReadsOf(s.UserId).Where(r => r.AcknowledgedAtUtc != null);
        return LiveFor(s.BranchId).AnyAsync(a => a.RequireAck && !acked.Any(r => r.AnnouncementId == a.Id));
    }

    /// <summary>Lần mở đầu tiên ghi ViewedAtUtc; mở lại không đổi (BR-82).</summary>
    public async Task MarkViewedAsync(UserScope s, int id)
    {
        if (await GetForRepAsync(s, id) is null) return;
        await ReadRowAsync(s.UserId, id);
    }

    /// <summary>"Đã hiểu": ghi AcknowledgedAtUtc một lần (BR-82). Trả câu lỗi hoặc null.</summary>
    public async Task<string?> AcknowledgeAsync(UserScope s, int id)
    {
        var a = await GetForRepAsync(s, id);
        if (a is null) return NotFound;
        var read = await ReadRowAsync(s.UserId, id);
        if (read.AcknowledgedAtUtc is null)
        {
            read.AcknowledgedAtUtc = clock.UtcNow;
            await db.SaveChangesAsync();
        }
        return null;
    }

    private async Task<AnnouncementRead> ReadRowAsync(Guid userId, int id)
    {
        var read = await db.AnnouncementReads.FirstOrDefaultAsync(r => r.UserId == userId && r.AnnouncementId == id);
        if (read is not null) return read;
        read = new AnnouncementRead { AnnouncementId = id, UserId = userId, ViewedAtUtc = clock.UtcNow };
        db.AnnouncementReads.Add(read);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException)
        {
            // Hai lần mở cùng lúc: dòng kia đã ghi trước
            db.Entry(read).State = EntityState.Detached;
            read = await db.AnnouncementReads.SingleAsync(r => r.UserId == userId && r.AnnouncementId == id);
        }
        return read;
    }
}
