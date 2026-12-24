using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Một hướng xử lý gửi từ form. Id null là thêm mới. ActualValue chỉ dùng với cách đo tự ghi.</summary>
public sealed record DirectiveInput(int? Id, string Text, string? OwnerRole, int? OwnerBranchId, string Metric, decimal? TargetValue, decimal? ActualValue = null);

/// <summary>Hướng xử lý (BR-172): tối đa 5, người lo là vai trò (kèm phân hiệu nếu cần) chứ không giao cho một chuyên viên (BR-219), có cách đo.</summary>
public partial class MonthSessionService
{
    public const int MaxDirectives = 5;
    public const string TooMany = "Tối đa 5 hướng xử lý.";
    public const string NeedOwner = "Chọn người lo cho hướng xử lý.";
    public const string NeedText = "Ghi nội dung hướng xử lý.";
    public const string TextTooLong = "Nội dung tối đa 200 ký tự.";
    public const string BadMetric = "Chọn cách đo trong danh sách.";
    public const string CannotDelete = "Phiên đã phát hành, chỉ sửa được chữ, không xóa hướng xử lý.";

    /// <summary>Vai trò được chọn làm người lo. Không có chuyên viên (BR-219).</summary>
    public static readonly IReadOnlyList<string> OwnerRoles = [AppRoles.Admin, AppRoles.Supervisor, AppRoles.Analyst];

    /// <summary>"Trưởng phòng", "Giám sát Lạng Sơn"...</summary>
    public static string OwnerLabel(string role, string? branchName) =>
        branchName is null ? AppRoles.Display(role) : $"{AppRoles.Display(role)} {branchName.Replace("Phân hiệu ", "")}";

    /// <summary>Thêm hoặc sửa một hướng xử lý. Sửa được khi phiên chưa chốt; mọi thay đổi vào nhật ký (IAudited).</summary>
    public async Task<string?> SaveDirectiveAsync(UserScope s, int sessionId, DirectiveInput input, CancellationToken ct = default)
    {
        if (!s.Can(Perm.SessionManage)) return CannotManage;
        var session = await db.MonthSessions.Include(x => x.Directives).FirstOrDefaultAsync(x => x.Id == sessionId, ct);
        if (session is null) return NotFound;
        if (session.Status == SessionStatus.Closed) return SessionClosed;
        var text = input.Text?.Trim() ?? "";
        if (text.Length == 0) return NeedText;
        if (text.Length > 200) return TextTooLong;
        if (input.OwnerRole is null || !OwnerRoles.Contains(input.OwnerRole)) return NeedOwner;
        if (input.OwnerBranchId is { } b && !await db.Branches.AnyAsync(x => x.Id == b, ct)) return NeedOwner;
        if (!DirectiveMetrics.IsValid(input.Metric)) return BadMetric;

        SessionDirective? d;
        if (input.Id is { } id)
        {
            d = session.Directives.FirstOrDefault(x => x.Id == id);
            if (d is null) return NotFound;
        }
        else
        {
            if (session.Directives.Count >= MaxDirectives) return TooMany;
            var order = Enumerable.Range(1, MaxDirectives).First(o => session.Directives.All(x => x.Order != o));
            session.Directives.Add(d = new SessionDirective { Order = order });
        }
        (d.Text, d.OwnerRole, d.OwnerBranchId, d.Metric, d.TargetValue) = (text, input.OwnerRole, input.OwnerBranchId, input.Metric, input.TargetValue);
        if (DirectiveMetrics.Parse(input.Metric)!.Value.Kind == DirectiveMetric.Manual && input.ActualValue is { } actual)
            (d.ActualValue, d.ActualAtUtc) = (actual, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Bỏ hướng xử lý: chỉ khi phiên còn Chuẩn bị (đã phát hành thì chỉ sửa chữ). Các mục sau dồn lên.</summary>
    public async Task<string?> DeleteDirectiveAsync(UserScope s, int directiveId, CancellationToken ct = default)
    {
        if (!s.Can(Perm.SessionManage)) return CannotManage;
        var d = await db.SessionDirectives.Include(x => x.Session).ThenInclude(x => x.Directives).FirstOrDefaultAsync(x => x.Id == directiveId, ct);
        if (d is null) return NotFound;
        if (d.Session.Status != SessionStatus.Preparing || d.Session.PublishedAtUtc is not null) return CannotDelete;
        var rest = d.Session.Directives.Where(x => x.Id != d.Id).OrderBy(x => x.Order).ToList();
        db.SessionDirectives.Remove(d);
        await db.SaveChangesAsync(ct);
        for (var i = 0; i < rest.Count; i++) rest[i].Order = i + 1;
        if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Tính lại số đo các hướng xử lý của phiên tới asOf (job đêm, lúc chốt sổ). Phiên đã chốt thì giữ nguyên.</summary>
    public async Task RefreshDirectiveActualsAsync(int sessionId, DateOnly asOf, CancellationToken ct = default)
    {
        var session = await db.MonthSessions.Include(x => x.Directives).FirstOrDefaultAsync(x => x.Id == sessionId, ct);
        if (session is null || session.Status == SessionStatus.Closed) return;
        foreach (var d in session.Directives.Where(d => DirectiveMetrics.Parse(d.Metric)?.Kind is not (null or DirectiveMetric.Manual)))
        {
            var v = await metrics.ComputeAsync(d, session.Year, session.Month, asOf, ct);
            if (v != d.ActualValue) (d.ActualValue, d.ActualAtUtc) = (v, clock.UtcNow);
        }
        if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync(ct);
    }
}
