using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public record BranchInput(int? Id, string? Name, int ProvinceId, bool IsActive);
public record BranchRow(int Id, string Name, int ProvinceId, string Province, bool IsActive, IReadOnlyList<string> Supervisors, int Reps);
public record ReasonInput(int? Id, string? Name, bool RequiresNote, int SortOrder, bool IsActive);
public record NoteInput(int? Id, string? Text, int SortOrder, bool IsActive);

/// <summary>Danh mục đơn giản: phân hiệu, lý do không bán, ghi chú nhanh. Không xóa, chỉ ngưng dùng (BR-60). Không giữ bản tạm nên đổi là thấy ngay (BR-58).</summary>
public class CatalogService(AppDbContext db, ScopeService scope)
{
    public Task<List<Branch>> BranchesAsync(UserScope s, bool includeInactive = false) =>
        scope.Branches(s).AsNoTracking().Include(b => b.Province).Where(b => includeInactive || b.IsActive).OrderBy(b => b.Name).ToListAsync();

    public Task<List<BranchRow>> BranchRowsAsync(UserScope s) =>
        scope.Branches(s).OrderBy(b => b.Name).Select(b => new BranchRow(b.Id, b.Name, b.ProvinceId, b.Province.Name, b.IsActive,
            (from x in db.SupervisorBranches join u in db.Users on x.UserId equals u.Id where x.BranchId == b.Id orderby u.FullName select u.FullName).ToList(),
            db.Users.Count(u => u.BranchId == b.Id && u.Status != AccountStatus.Left))).ToListAsync();

    public async Task<ServiceResult<int>> SaveBranchAsync(UserScope s, BranchInput input)
    {
        s.EnsureCanEditCatalog();
        var name = input.Name?.Trim() ?? "";
        if (name.Length is 0 or > 100) return ServiceResult<int>.Fail("Name", "Nhập tên phân hiệu, tối đa 100 ký tự.");
        if (!await db.Provinces.AnyAsync(p => p.Id == input.ProvinceId)) return ServiceResult<int>.Fail("ProvinceId", "Chọn tỉnh.");
        if (await db.Branches.AnyAsync(b => b.Id != (input.Id ?? 0) && b.Name.ToLower() == name.ToLower()))
            return ServiceResult<int>.Fail("Name", "Đã có phân hiệu tên này.");

        Branch? b;
        if (input.Id is { } id)
        {
            b = await scope.Branches(s).SingleOrDefaultAsync(x => x.Id == id);
            if (b is null) return ServiceResult<int>.Fail("Không tìm thấy phân hiệu này.");
        }
        // Giám sát chỉ phụ trách vài phân hiệu mà tạo phân hiệu mới thì chính họ cũng không thấy
        else if (!s.AllBranches) return ServiceResult<int>.Fail("Name", "Thêm phân hiệu cần tài khoản phụ trách cả phòng.");
        else db.Branches.Add(b = new Branch());

        (b.Name, b.ProvinceId, b.IsActive) = (name, input.ProvinceId, input.IsActive);
        await db.SaveChangesAsync();
        return ServiceResult<int>.Success(b.Id);
    }

    /// <summary>Lý do đang dùng, theo thứ tự hiện trên phiếu đơn.</summary>
    public Task<List<NoSaleReason>> ActiveReasonsAsync() => db.NoSaleReasons.AsNoTracking().Where(r => r.IsActive).OrderBy(r => r.SortOrder).ThenBy(r => r.Name).ToListAsync();

    public Task<List<NoSaleReason>> ReasonsAsync() => db.NoSaleReasons.AsNoTracking().OrderByDescending(r => r.IsActive).ThenBy(r => r.SortOrder).ThenBy(r => r.Name).ToListAsync();

    public async Task<ServiceResult<int>> SaveReasonAsync(UserScope s, ReasonInput input)
    {
        s.EnsureCanEditCatalog();
        var name = input.Name?.Trim() ?? "";
        if (name.Length is 0 or > 100) return ServiceResult<int>.Fail("Name", "Nhập lý do, tối đa 100 ký tự.");
        if (await db.NoSaleReasons.AnyAsync(x => x.Id != (input.Id ?? 0) && x.Name.ToLower() == name.ToLower()))
            return ServiceResult<int>.Fail("Name", "Đã có lý do này.");

        var r = input.Id is { } id ? await db.NoSaleReasons.FindAsync(id) : db.NoSaleReasons.Add(new NoSaleReason()).Entity;
        if (r is null) return ServiceResult<int>.Fail("Không tìm thấy lý do này.");
        (r.Name, r.RequiresNote, r.SortOrder, r.IsActive) = (name, input.RequiresNote, input.SortOrder, input.IsActive);
        await db.SaveChangesAsync();
        return ServiceResult<int>.Success(r.Id);
    }

    /// <summary>Ghi chú nhanh đang dùng (BR-95).</summary>
    public Task<List<QuickNote>> ActiveNotesAsync() => db.QuickNotes.AsNoTracking().Where(n => n.IsActive).OrderBy(n => n.SortOrder).ThenBy(n => n.Text).ToListAsync();

    public Task<List<QuickNote>> NotesAsync() => db.QuickNotes.AsNoTracking().OrderByDescending(n => n.IsActive).ThenBy(n => n.SortOrder).ThenBy(n => n.Text).ToListAsync();

    public async Task<ServiceResult<int>> SaveNoteAsync(UserScope s, NoteInput input)
    {
        s.EnsureCanEditCatalog();
        var text = input.Text?.Trim() ?? "";
        if (text.Length is 0 or > 100) return ServiceResult<int>.Fail("Text", "Nhập ghi chú, tối đa 100 ký tự.");
        if (await db.QuickNotes.AnyAsync(x => x.Id != (input.Id ?? 0) && x.Text.ToLower() == text.ToLower()))
            return ServiceResult<int>.Fail("Text", "Đã có ghi chú này.");

        var n = input.Id is { } id ? await db.QuickNotes.FindAsync(id) : db.QuickNotes.Add(new QuickNote()).Entity;
        if (n is null) return ServiceResult<int>.Fail("Không tìm thấy ghi chú này.");
        (n.Text, n.SortOrder, n.IsActive) = (text, input.SortOrder, input.IsActive);
        await db.SaveChangesAsync();
        return ServiceResult<int>.Success(n.Id);
    }
}
