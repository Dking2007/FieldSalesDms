using System.Linq.Expressions;
using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public record SalesAreaInput(int? Id, string? Name, int BranchId, int SortOrder, bool IsActive, int[]? CommuneIds);

/// <summary>Khu vực bán hàng và người phụ trách (BR-153, BR-179, BR-180).</summary>
public class SalesAreaService(AppDbContext db, ScopeService scope, SettingService settings, IAuditContext audit, IClock clock)
{
    public Task<List<SalesArea>> ListAsync(UserScope s) => scope.SalesAreas(s).AsNoTracking().AsSplitQuery()
        .Include(a => a.Branch).Include(a => a.Communes).ThenInclude(c => c.Commune).Include(a => a.Assignments).ThenInclude(x => x.Rep)
        .OrderBy(a => a.Branch.Name).ThenByDescending(a => a.IsActive).ThenBy(a => a.SortOrder).ThenBy(a => a.Name).ToListAsync();

    public async Task<ServiceResult<int>> SaveAsync(UserScope s, SalesAreaInput input)
    {
        s.EnsureCanEditCatalog();
        var name = input.Name?.Trim() ?? "";
        var communeIds = (input.CommuneIds ?? []).Distinct().ToArray();
        if (name.Length is 0 or > 100) return ServiceResult<int>.Fail("Name", "Nhập tên khu vực, tối đa 100 ký tự.");

        SalesArea? area;
        if (input.Id is { } id)
        {
            area = await scope.SalesAreas(s).Include(a => a.Branch).Include(a => a.Communes).ThenInclude(c => c.Commune).SingleOrDefaultAsync(a => a.Id == id);
            if (area is null) return ServiceResult<int>.Fail("Không tìm thấy khu vực này.");
        }
        else
        {
            var branch = await scope.Branches(s).SingleOrDefaultAsync(b => b.Id == input.BranchId);
            if (branch is null) return ServiceResult<int>.Fail("BranchId", "Chọn phân hiệu.");
            area = new SalesArea { Branch = branch, BranchId = branch.Id };
        }

        if (await db.SalesAreas.AnyAsync(a => a.Id != area.Id && a.BranchId == area.BranchId && a.Name.ToLower() == name.ToLower()))
            return ServiceResult<int>.Fail("Name", "Phân hiệu này đã có khu vực tên đó.");

        var communes = await db.Communes.Where(c => communeIds.Contains(c.Id)).OrderBy(c => c.Name).ToListAsync();
        if (communes.Count != communeIds.Length) return ServiceResult<int>.Fail("CommuneIds", "Có xã, phường không còn trong danh mục. Tải lại trang rồi chọn lại.");
        if (communes.FirstOrDefault(c => c.ProvinceId != area.Branch.ProvinceId) is { } outside)
            return ServiceResult<int>.Fail("CommuneIds", $"Xã {outside.Name} không thuộc tỉnh của phân hiệu này.");
        // Khu vực ngưng dùng không giữ xã
        if (input.IsActive && await db.SalesAreaCommunes
                .Where(x => x.SalesAreaId != area.Id && x.SalesArea.BranchId == area.BranchId && x.SalesArea.IsActive && communeIds.Contains(x.CommuneId))
                .Select(x => new { Commune = x.Commune.Name, Area = x.SalesArea.Name }).FirstOrDefaultAsync() is { } taken)
            return ServiceResult<int>.Fail("CommuneIds", $"Xã {taken.Commune} đã thuộc khu vực {taken.Area}.");

        if (area.Id == 0) db.SalesAreas.Add(area);
        var before = area.Communes.Select(c => c.Commune.Name).Order().ToList();
        (area.Name, area.SortOrder, area.IsActive) = (name, input.SortOrder, input.IsActive);
        area.Communes.RemoveAll(c => !communeIds.Contains(c.CommuneId));
        area.Communes.AddRange(communes.Where(c => area.Communes.All(x => x.CommuneId != c.Id)).Select(c => new SalesAreaCommune { CommuneId = c.Id, Commune = c }).ToList());

        // Bảng nối không phải IAudited, ghi tên xã cho người đọc nhật ký
        var after = communes.Select(c => c.Name).Order().ToList();
        if (!before.SequenceEqual(after))
            db.AuditLogs.Add(new AuditLog
            {
                AtUtc = clock.UtcNow, UserId = audit.UserId, Entity = nameof(SalesArea), Key = name, Action = AuditAction.Update, Reason = audit.Reason,
                OldValues = JsonSerializer.Serialize(new { Communes = string.Join(", ", before) }), NewValues = JsonSerializer.Serialize(new { Communes = string.Join(", ", after) }),
            });
        await db.SaveChangesAsync();
        return ServiceResult<int>.Success(area.Id);
    }

    /// <summary>Giao khu vực. Trả câu lỗi, hoặc null.</summary>
    public async Task<string?> AssignAsync(UserScope s, int areaId, Guid repId, AreaRole role, DateOnly from)
    {
        s.Require(Perm.AreasAssign, "Bạn không có quyền phân công khu vực.");
        var area = await scope.SalesAreas(s).SingleOrDefaultAsync(a => a.Id == areaId);
        if (area is null) return "Không tìm thấy khu vực này.";
        if (!area.IsActive) return "Khu vực này đã ngưng dùng.";
        var rep = await scope.Reps(s).SingleOrDefaultAsync(u => u.Id == repId);
        if (rep is null) return "Chọn một chuyên viên đang làm việc.";
        if (rep.BranchId != area.BranchId) return "Chỉ giao khu vực cho chuyên viên cùng phân hiệu.";
        if (role == AreaRole.Secondary && !await settings.GetBoolAsync("AllowMultiRepPerArea", false)) return "Chưa bật cho phép nhiều chuyên viên một khu vực.";

        // Trùng thời gian: lần giao cũ còn hiệu lực vào ngày bắt đầu mới, hoặc sau đó
        var overlapping = db.SalesAreaAssignments.Where(a => a.ToDate == null || a.ToDate >= from);
        if (role == AreaRole.Primary && await overlapping.AnyAsync(a => a.SalesAreaId == areaId && a.Role == AreaRole.Primary)) return "Khu vực này đã có người phụ trách chính.";
        if (await overlapping.AnyAsync(a => a.RepId == repId)) return "Chuyên viên này đang phụ trách khu vực khác.";

        db.SalesAreaAssignments.Add(new SalesAreaAssignment { SalesArea = area, RepId = repId, Role = role, FromDate = from });
        await db.SaveChangesAsync();
        return null;
    }

    public Task<SalesArea?> AreaOfCommuneAsync(int communeId) =>
        db.SalesAreas.AsNoTracking().FirstOrDefaultAsync(a => a.IsActive && a.Communes.Any(c => c.CommuneId == communeId));

    /// <summary>Người phụ trách chính nơi có xã này, để gán sẵn cho điểm bán (BR-179).</summary>
    public Task<Guid?> PrimaryRepOfCommuneAsync(int communeId, DateOnly on) => db.SalesAreaAssignments.Where(ActiveOn(on))
        .Where(a => a.Role == AreaRole.Primary && a.SalesArea.IsActive && a.SalesArea.Communes.Any(c => c.CommuneId == communeId))
        .Select(a => (Guid?)a.RepId).FirstOrDefaultAsync();

    public Task<SalesAreaAssignment?> ActiveAreaOfRepAsync(Guid repId, DateOnly on) =>
        db.SalesAreaAssignments.AsNoTracking().Include(a => a.SalesArea).Where(ActiveOn(on)).FirstOrDefaultAsync(a => a.RepId == repId);

    public static Expression<Func<SalesAreaAssignment, bool>> ActiveOn(DateOnly on) => a => a.FromDate <= on && (a.ToDate == null || a.ToDate >= on);
}
