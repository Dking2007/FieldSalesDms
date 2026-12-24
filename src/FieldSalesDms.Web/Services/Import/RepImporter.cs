using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Import;

/// <summary>Chuyên viên (BR-184 bước 4). Tài khoản chưa có mật khẩu, cấp mật khẩu tạm lúc bàn giao máy (BR-209).</summary>
public class RepImporter(AppDbContext db, ScopeService scope, UserAdminService users, IClock clock) : IRowImporter
{
    public ImportKind Kind => ImportKind.Reps;

    public IReadOnlyList<ImportField> Fields { get; } =
    [
        new("Name", "Họ tên", "Bắt buộc.", "Nguyễn Văn An", "họ và tên", "tên chuyên viên", "chuyên viên"),
        new("Phone", "Điện thoại", "Bắt buộc, dùng để đăng nhập.", "0912 345 678", "sđt", "số điện thoại", "đt"),
        new("Branch", "Phân hiệu", "Bắt buộc. Đúng tên trong danh mục.", "Phân hiệu Lạng Sơn"),
        new("Area", "Khu vực", "Khu vực phụ trách chính. Trống thì giao sau.", "Khu vực 1", "khu vực phụ trách"),
        new("Start", "Ngày vào làm", "Ngày/tháng/năm. Không bắt buộc.", "01/03/2024", "ngày bắt đầu"),
    ];

    public async Task CheckAsync(UserScope s, ImportBatch batch)
    {
        s.Require(Perm.UsersManage, "Bạn không có quyền quản lý tài khoản.");
        if (batch.Rows.Any(r => r.Get("Area") != "")) s.Require(Perm.AreasAssign, "Bạn không có quyền phân công khu vực.");
        var today = clock.BusinessDate(clock.UtcNow);
        var taken = (await db.Users.Select(u => u.UserName!).ToListAsync()).ToHashSet();
        var branches = (await scope.ManagedBranches(s).AsNoTracking().ToListAsync()).ToLookup(b => TextSearch.Fold(b.Name));
        var areas = (await scope.SalesAreas(s).AsNoTracking().Include(a => a.Assignments).Where(a => a.IsActive).ToListAsync()).ToLookup(a => a.BranchId);
        Dictionary<string, int> seenPhone = [];
        Dictionary<int, int> seenArea = [];
        foreach (var r in batch.Rows)
        {
            if (r.Get("Name").Length is 0 or > 100) r.Review("Họ tên từ 1 đến 100 ký tự");
            r.CheckPhone("Phone");
            var phone = PhoneNumber.Normalize(r.Get("Phone"));
            if (phone is null) r.Error("Số điện thoại gồm 10 số, bắt đầu bằng 0.");
            else if (taken.Contains(phone)) r.Error("Số điện thoại này đã có tài khoản.");
            else if (!seenPhone.TryAdd(phone, r.No)) r.Error($"Trùng số với dòng {seenPhone[phone]}");
            var start = ExcelSheetReader.Date(r.Get("Start"));
            if (r.Get("Start") != "" && start is null) r.Review("Ngày vào làm chưa đúng");
            if (r.FindByName(branches, "Branch", "phân hiệu") is not { } b) continue;
            r.Ids["BranchId"] = b.Id;
            if (r.Get("Area") == "" || r.FindByName(areas[b.Id].ToLookup(a => TextSearch.Fold(a.Name)), "Area", "khu vực") is not { } area) continue;
            r.Ids["AreaId"] = area.Id;
            if (area.Assignments.Any(a => a.Role == AreaRole.Primary && (a.ToDate == null || a.ToDate >= (start ?? today)))) r.Error("Khu vực này đã có người phụ trách chính.");
            else if (!seenArea.TryAdd(area.Id, r.No)) r.Error($"Khu vực đã giao cho người ở dòng {seenArea[area.Id]}");
        }
    }

    public async Task<int> CommitAsync(UserScope s, ImportBatch batch, IReadOnlyList<ImportRow> rows)
    {
        foreach (var r in rows)
            (await users.CreateAsync(s, new(r.Get("Name"), r.Get("Phone"), AppRoles.Rep, r.Ids["BranchId"], r.Ids.TryGetValue("AreaId", out var a) ? a : null, ExcelSheetReader.Date(r.Get("Start")), null), withPassword: false)).OrThrow(r);
        return rows.Count;
    }
}
