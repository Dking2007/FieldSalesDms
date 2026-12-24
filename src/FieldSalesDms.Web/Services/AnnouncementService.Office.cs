using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>ExpiresOn: hiện đến hết ngày này (giờ Việt Nam).</summary>
public sealed record AnnouncementInput(int? Id, string? Title, string? Body, AnnouncementType Type, int? ProductId,
    IReadOnlyList<int> BranchIds, bool RequireAck, DateOnly? ExpiresOn);

public enum NoticeState { Draft, Scheduled, Live, Expired, Archived }

public sealed record AnnouncementRow(int Id, string Title, AnnouncementType Type, NoticeState State, bool RequireAck, bool IsAutoDraft,
    DateTime? PublishedAtUtc, DateTime? ExpiresAtUtc, string Target, int Targets, int Done, bool CanManage);

public sealed record TrackRow(Guid RepId, string RepName, string BranchName, string? Phone, DateTime? ViewedAtUtc, DateTime? AcknowledgedAtUtc);

public sealed record AnnouncementTracking(Announcement Notice, NoticeState State, string Target, int Targets, int Viewed, int Acknowledged, bool CanManage, IReadOnlyList<TrackRow> Rows);

/// <summary>Phía văn phòng (A17): soạn, đăng, gỡ, theo dõi ai đã xem, đã xác nhận (BR-80, BR-82). Không có nút nhắc (BR-219): màn theo dõi có số điện thoại để gọi.</summary>
public partial class AnnouncementService
{
    public const string OnlyOwnBranches = "Bạn chỉ gửi được cho phân hiệu mình phụ trách.";
    public const string CannotManage = "Bạn không sửa được thông báo này.";
    public const int ArchiveAfterDays = 90;

    public static NoticeState StateOf(Announcement a, DateTime now) =>
        a.Status == AnnouncementStatus.Draft ? NoticeState.Draft
        : a.PublishedAtUtc > now ? NoticeState.Scheduled
        : a.ExpiresAtUtc is { } e && e <= now ? (e.AddDays(ArchiveAfterDays) <= now ? NoticeState.Archived : NoticeState.Expired)
        : NoticeState.Live;

    /// <summary>Thông báo văn phòng này thấy: toàn phòng, hoặc gửi tới ít nhất một phân hiệu mình phụ trách.</summary>
    private IQueryable<Announcement> Visible(UserScope s) => s.BranchIds is null ? db.Announcements
        : db.Announcements.Where(a => !a.Branches.Any() || a.Branches.Any(b => s.BranchIds.Contains(b.BranchId)));

    private static bool CanManage(UserScope s, Announcement a) => s.Can(Perm.AnnouncementsSend)
        && (s.BranchIds is null || (a.Branches.Count == 0 ? a.Status == AnnouncementStatus.Draft : a.Branches.All(b => s.BranchIds.Contains(b.BranchId))));

    private static void EnsureCanView(UserScope s)
    {
        if (!s.Can(Perm.AnnouncementsSend) && !s.Can(Perm.ReportsView)) throw new ForbiddenException("Bạn không xem được thông báo.");
    }

    /// <summary>Chuyên viên đang làm việc nhận thông báo: toàn phòng hoặc thuộc các phân hiệu đích, trong phạm vi người xem.</summary>
    private IQueryable<AppUser> TargetReps(UserScope s, IReadOnlyCollection<int> branchIds)
    {
        var q = scope.Reps(s).Where(u => u.Status == AccountStatus.Active);
        return branchIds.Count == 0 ? q : q.Where(u => u.BranchId != null && branchIds.Contains(u.BranchId.Value));
    }

    private async Task<string> TargetLabelAsync(IReadOnlyCollection<int> branchIds)
    {
        if (branchIds.Count == 0) return "Toàn phòng";
        var names = await db.Branches.Where(b => branchIds.Contains(b.Id)).OrderBy(b => b.Name).Select(b => b.Name).ToListAsync();
        return string.Join(", ", names);
    }

    /// <summary>Nháp, đang hiện, hết hạn; mới trước. Thông báo hết hạn quá 90 ngày (lưu trữ) chỉ hiện khi includeArchived.</summary>
    public async Task<IReadOnlyList<AnnouncementRow>> ListForOfficeAsync(UserScope s, bool includeArchived = false)
    {
        EnsureCanView(s);
        var now = clock.UtcNow;
        var list = await Visible(s).AsNoTracking().Include(a => a.Branches).OrderByDescending(a => a.Status == AnnouncementStatus.Draft)
            .ThenByDescending(a => a.PublishedAtUtc ?? a.CreatedAtUtc).ToListAsync();
        var rows = new List<AnnouncementRow>();
        foreach (var a in list)
        {
            var state = StateOf(a, now);
            if (state == NoticeState.Archived && !includeArchived) continue;
            var branches = a.Branches.Select(b => b.BranchId).ToList();
            int targets = 0, done = 0;
            if (a.Status == AnnouncementStatus.Published)
            {
                var reps = TargetReps(s, branches);
                targets = await reps.CountAsync();
                done = await db.AnnouncementReads.CountAsync(r => r.AnnouncementId == a.Id && reps.Any(u => u.Id == r.UserId) && (a.RequireAck ? r.AcknowledgedAtUtc != null : true));
            }
            rows.Add(new(a.Id, a.Title, a.Type, state, a.RequireAck, a.IsAutoDraft, a.PublishedAtUtc, a.ExpiresAtUtc, await TargetLabelAsync(branches), targets, done, CanManage(s, a)));
        }
        return rows;
    }

    public async Task<Announcement?> GetForOfficeAsync(UserScope s, int id)
    {
        EnsureCanView(s);
        return await Visible(s).AsNoTracking().Include(a => a.Branches).FirstOrDefaultAsync(a => a.Id == id);
    }

    public bool CanManageNotice(UserScope s, Announcement a) => CanManage(s, a);

    /// <summary>Từng chuyên viên đích: lúc xem, lúc xác nhận; người chưa đọc lên đầu (BR-82).</summary>
    public async Task<AnnouncementTracking?> GetTrackingAsync(UserScope s, int id)
    {
        if (await GetForOfficeAsync(s, id) is not { } a) return null;
        var branches = a.Branches.Select(b => b.BranchId).ToList();
        var rows = await TargetReps(s, branches)
            .Select(u => new
            {
                u.Id, u.FullName, Branch = db.Branches.Where(b => b.Id == u.BranchId).Select(b => b.Name).FirstOrDefault(), u.PhoneNumber,
                Read = db.AnnouncementReads.Where(r => r.AnnouncementId == id && r.UserId == u.Id).Select(r => new { r.ViewedAtUtc, r.AcknowledgedAtUtc }).FirstOrDefault(),
            }).ToListAsync();
        var list = rows.Select(r => new TrackRow(r.Id, r.FullName, r.Branch ?? "", r.PhoneNumber, r.Read?.ViewedAtUtc, r.Read?.AcknowledgedAtUtc))
            .OrderBy(r => r.ViewedAtUtc is not null).ThenBy(r => r.AcknowledgedAtUtc is not null).ThenBy(r => r.BranchName).ThenBy(r => r.RepName).ToList();
        return new(a, StateOf(a, clock.UtcNow), await TargetLabelAsync(branches), list.Count, list.Count(r => r.ViewedAtUtc is not null), list.Count(r => r.AcknowledgedAtUtc is not null), CanManage(s, a), list);
    }

    /// <summary>Lưu nháp. Giám sát có phân hiệu được giao mà để trống đối tượng → lưu thành các phân hiệu của mình (không thành toàn phòng).</summary>
    public async Task<ServiceResult<int>> SaveDraftAsync(UserScope s, AnnouncementInput input)
    {
        s.Require(Perm.AnnouncementsSend, "Bạn không gửi được thông báo.");
        var a = input.Id is { } id ? await Visible(s).Include(x => x.Branches).FirstOrDefaultAsync(x => x.Id == id) : new Announcement { CreatedById = s.UserId };
        if (a is null) return ServiceResult<int>.Fail(NotFound);
        if (a.Id != 0 && !CanManage(s, a)) return ServiceResult<int>.Fail(CannotManage);
        if (a.Status == AnnouncementStatus.Published) return ServiceResult<int>.Fail("Thông báo đã đăng không sửa được nội dung. Gỡ rồi soạn thông báo mới.");

        var errors = new Dictionary<string, string>();
        var title = input.Title?.Trim() ?? "";
        var body = input.Body?.Trim() ?? "";
        if (title.Length > 120) errors["Title"] = "Tiêu đề tối đa 120 ký tự.";
        if (body.Length > 4000) errors["Body"] = "Nội dung tối đa 4000 ký tự.";
        if (!Enum.IsDefined(input.Type)) errors["Type"] = "Chọn loại thông báo.";
        var branches = input.BranchIds.Distinct().ToList();
        if (s.BranchIds is { } own)
        {
            if (branches.Any(b => !own.Contains(b))) errors["BranchIds"] = OnlyOwnBranches;
            else if (branches.Count == 0) branches = [.. own];
        }
        if (branches.Count > 0 && await db.Branches.CountAsync(b => branches.Contains(b.Id)) != branches.Count) errors["BranchIds"] = "Phân hiệu không còn.";
        if (input.ProductId is { } pid && !await db.Products.AnyAsync(p => p.Id == pid)) errors["ProductId"] = "Không tìm thấy sản phẩm này.";
        if (errors.Count > 0) return ServiceResult<int>.Fail(errors);

        (a.Title, a.Body, a.Type, a.ProductId, a.RequireAck) = (title, body, input.Type, input.ProductId, input.RequireAck);
        a.ExpiresAtUtc = input.ExpiresOn is { } d ? clock.StartOfDayUtc(d.AddDays(1)) : null;
        a.Branches.RemoveAll(b => !branches.Contains(b.BranchId));
        foreach (var b in branches.Where(b => a.Branches.All(x => x.BranchId != b))) a.Branches.Add(new AnnouncementBranch { BranchId = b });
        if (a.Id == 0) db.Announcements.Add(a);
        await db.SaveChangesAsync();
        return ServiceResult<int>.Success(a.Id);
    }

    /// <summary>Đăng ngay: cần tiêu đề, nội dung, hạn hiển thị sau lúc này (BR-80).</summary>
    public async Task<ServiceResult<int>> PublishAsync(UserScope s, int id)
    {
        s.Require(Perm.AnnouncementsSend, "Bạn không gửi được thông báo.");
        var a = await Visible(s).Include(x => x.Branches).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return ServiceResult<int>.Fail(NotFound);
        if (!CanManage(s, a)) return ServiceResult<int>.Fail(CannotManage);
        if (a.Status == AnnouncementStatus.Published) return ServiceResult<int>.Fail("Thông báo này đã đăng.");
        var now = clock.UtcNow;
        var errors = new Dictionary<string, string>();
        if (string.IsNullOrWhiteSpace(a.Title)) errors["Title"] = "Nhập tiêu đề.";
        if (string.IsNullOrWhiteSpace(a.Body)) errors["Body"] = "Nhập nội dung.";
        if (a.ExpiresAtUtc is not { } e || e <= now) errors["ExpiresOn"] = "Chọn ngày hiện đến, từ hôm nay trở đi.";
        if (s.BranchIds is { } own && a.Branches.Count == 0) errors["BranchIds"] = OnlyOwnBranches;
        if (errors.Count > 0) return ServiceResult<int>.Fail(errors);
        (a.Status, a.PublishedAtUtc) = (AnnouncementStatus.Published, now);
        await db.SaveChangesAsync();
        return ServiceResult<int>.Success(a.Id);
    }

    /// <summary>"Gỡ": hết hạn ngay, thôi chặn chuyên viên ngay. Trả câu lỗi hoặc null.</summary>
    public async Task<string?> WithdrawAsync(UserScope s, int id)
    {
        s.Require(Perm.AnnouncementsSend, "Bạn không gửi được thông báo.");
        var a = await Visible(s).Include(x => x.Branches).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return NotFound;
        if (!CanManage(s, a)) return CannotManage;
        if (a.Status != AnnouncementStatus.Published) return "Thông báo chưa đăng.";
        var now = clock.UtcNow;
        if (a.ExpiresAtUtc is { } e && e <= now) return null;
        a.ExpiresAtUtc = now;
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>Ảnh kèm bản nháp (UploadService, thư mục notices).</summary>
    public async Task<string?> SetImageAsync(UserScope s, int id, Stream content)
    {
        s.Require(Perm.AnnouncementsSend, "Bạn không gửi được thông báo.");
        var a = await Visible(s).Include(x => x.Branches).FirstOrDefaultAsync(x => x.Id == id);
        if (a is null) return NotFound;
        if (!CanManage(s, a) || a.Status != AnnouncementStatus.Draft) return CannotManage;
        try { a.ImagePath = await uploads.SaveImageAsync(content, "notices"); }
        catch (ArgumentException e) { return e.Message; }
        await db.SaveChangesAsync();
        return null;
    }
}
