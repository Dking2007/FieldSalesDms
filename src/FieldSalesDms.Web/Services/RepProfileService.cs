using FieldSalesDms.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Đầu trang hồ sơ chuyên viên (A23). CanScores: được xem điểm KPI (kpi.view); CanTravel: được xem hành trình, địa điểm (travel.view, BR-126).</summary>
public sealed record RepHeader(Guid Id, string Name, string Phone, int? BranchId, string Branch, string? Area, DateOnly? StartDate, DateOnly? EndDate, bool CanScores, bool CanTravel);

/// <summary>Hồ sơ chuyên viên (A23): ai mở được (KpiAccess.CanViewRepProfileAsync), thông tin đầu trang. Số liệu lấy từ KpiReadService, TravelService, StockService.</summary>
public class RepProfileService(AppDbContext db, KpiAccess access, IClock clock)
{
    /// <summary>Null khi không có quyền mở hồ sơ hoặc chuyên viên ngoài phạm vi (trang trả Forbid).</summary>
    public async Task<RepHeader?> GetAsync(UserScope s, Guid repId)
    {
        if (!await access.CanViewRepProfileAsync(s, repId)) return null;
        var today = clock.BusinessDate(clock.UtcNow);
        var u = await db.Users.AsNoTracking().Where(x => x.Id == repId)
            .Select(x => new { x.Id, x.FullName, x.UserName, x.BranchId, Branch = x.Branch != null ? x.Branch.Name : "", x.StartDate, x.EndDate }).SingleOrDefaultAsync();
        if (u is null) return null;
        var area = await db.SalesAreaAssignments.AsNoTracking().Where(SalesAreaService.ActiveOn(today)).Where(a => a.RepId == repId).Select(a => a.SalesArea.Name).FirstOrDefaultAsync();
        return new(u.Id, u.FullName, u.UserName ?? "", u.BranchId, u.Branch, area, u.StartDate, u.EndDate, await access.CanViewScoresAsync(s, repId), await access.CanViewTravelAsync(s, repId));
    }
}
