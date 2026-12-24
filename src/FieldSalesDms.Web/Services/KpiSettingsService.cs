using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Data.Seed;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public sealed record KpiWeightInput(string Code, int Weight, bool IsActive, decimal? DefaultTarget);

/// <summary>Mốc của một khu vực (chuyên viên đang phụ trách) để xem trên A25. Source null: chưa đủ dữ liệu (BR-183).</summary>
public sealed record BaselineRow(Guid RepId, string RepName, string Branch, string? Area, decimal? Revenue, decimal? Quantity, BaselineSource? Source)
{
    public string SourceLabel => Source switch
    {
        BaselineSource.SameMonthLastYear => "Cùng kỳ năm trước",
        BaselineSource.Last3MonthAverage => "Bình quân 3 tháng",
        _ => "Chưa đủ dữ liệu",
    };
}

public sealed record RepTargetRow(int Id, Guid RepId, string RepName, string KpiName, decimal Target, string Unit);

/// <summary>
/// A25 Trọng số KPI (BR-111..114): trọng số, bật/tắt, mục tiêu chung, mục tiêu riêng từng chuyên viên; mốc K01, K02 chỉ xem.
/// Mọi lần sửa qua IAudited nên có nhật ký kèm lý do. Lưu xong thì chấm lại các tháng chưa chốt (BR-116 tháng đã chốt giữ nguyên).
/// </summary>
public class KpiSettingsService(AppDbContext db, KpiService kpi, KpiAccess access, ScopeService scope, BaselineService baselines, IAuditContext audit)
{
    public const string AutoTarget = "Doanh thu và sản lượng dùng mốc tự tính, độ phủ sản phẩm mới so với trung bình toàn phòng, không đặt tay.";
    public const string NoPermission = "Chỉ người có quyền sửa trọng số KPI mới sửa được.";

    public Task<List<KpiDefinition>> ListAsync() => db.KpiDefinitions.AsNoTracking().OrderBy(k => k.SortOrder).ToListAsync();

    /// <summary>Lưu trọng số, bật/tắt, mục tiêu chung. Trả câu lỗi tiếng Việt hoặc null. Lỗi thì không lưu gì.</summary>
    public async Task<string?> SaveWeightsAsync(UserScope s, IReadOnlyList<KpiWeightInput> input, string? reason)
    {
        if (!access.CanEditKpiSettings(s)) return NoPermission;
        var defs = await db.KpiDefinitions.ToDictionaryAsync(k => k.Code);
        if (input.Any(i => !defs.ContainsKey(i.Code))) return "Không tìm thấy KPI này.";
        if (input.Any(i => i.Weight is < 0 or > 100)) return "Trọng số phải từ 0 đến 100.";
        if (input.Any(i => DefaultKpis.IsAutoTarget(i.Code) && i.DefaultTarget is not null)) return AutoTarget;
        if (input.Any(i => i.DefaultTarget is < 0)) return "Mục tiêu không được âm.";
        if (input.Any(i => !DefaultKpis.IsAutoTarget(i.Code) && i.IsActive && i.DefaultTarget is null or 0))
            return "KPI đang dùng cần có mục tiêu lớn hơn 0.";

        var after = defs.Values.ToDictionary(d => d.Code, d => (d.Weight, d.IsActive));
        foreach (var i in input) after[i.Code] = (i.Weight, i.IsActive);
        var total = after.Values.Where(x => x.IsActive).Sum(x => x.Weight);
        if (total != 100) return $"Tổng trọng số đang là {total}, phải bằng 100 mới lưu được.";

        foreach (var i in input)
        {
            var d = defs[i.Code];
            (d.Weight, d.IsActive) = (i.Weight, i.IsActive);
            if (!DefaultKpis.IsAutoTarget(i.Code)) d.DefaultTarget = i.DefaultTarget;
        }
        if (!db.ChangeTracker.HasChanges()) return null;
        audit.Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        await db.SaveChangesAsync();
        await kpi.RecomputeOpenMonthsAsync();
        return null;
    }

    /// <summary>Mục tiêu riêng của một chuyên viên trong tháng (K04..K12, BR-114). target null: bỏ, dùng lại mục tiêu chung.</summary>
    public async Task<string?> SetRepTargetAsync(UserScope s, Guid repId, int year, int month, string code, decimal? target, string? reason = null)
    {
        if (!access.CanEditKpiSettings(s)) return NoPermission;
        if (DefaultKpis.IsAutoTarget(code)) return AutoTarget;
        if (!await db.KpiDefinitions.AnyAsync(k => k.Code == code)) return "Không tìm thấy KPI này.";
        if (!await scope.Reps(s).AnyAsync(u => u.Id == repId)) return "Không tìm thấy chuyên viên này.";
        if (month is < 1 or > 12 || year is < 2000 or > 2100) return "Tháng không hợp lệ.";
        if (target is <= 0) return "Mục tiêu phải lớn hơn 0.";
        if (await kpi.IsRepMonthFinalAsync(repId, year, month)) return "Tháng này đã chốt KPI, không đổi mục tiêu được.";

        var row = await db.KpiTargets.SingleOrDefaultAsync(t => t.RepId == repId && t.Year == year && t.Month == month && t.KpiCode == code);
        if (target is null)
        {
            if (row is null) return null;
            db.KpiTargets.Remove(row);
        }
        else if (row is null) db.KpiTargets.Add(new KpiTarget { RepId = repId, Year = year, Month = month, KpiCode = code, Target = target.Value });
        else row.Target = target.Value;
        audit.Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        await db.SaveChangesAsync();
        if (await db.KpiMonthlyScores.AnyAsync(m => m.RepId == repId && m.Year == year && m.Month == month))
            await kpi.RecomputeAsync(repId, year, month, default);
        return null;
    }

    public async Task<IReadOnlyList<RepTargetRow>> RepTargetsAsync(UserScope s, int year, int month)
    {
        var units = await db.KpiDefinitions.AsNoTracking().ToDictionaryAsync(k => k.Code, k => (k.Name, k.Unit, k.SortOrder));
        var rows = await scope.ByRep(s, db.KpiTargets.AsNoTracking()).Where(t => t.Year == year && t.Month == month)
            .Join(db.Users, t => t.RepId, u => u.Id, (t, u) => new { t.Id, t.RepId, u.FullName, t.KpiCode, t.Target }).ToListAsync();
        return rows.OrderBy(r => r.FullName).ThenBy(r => units.GetValueOrDefault(r.KpiCode).SortOrder)
            .Select(r => new RepTargetRow(r.Id, r.RepId, r.FullName, units.GetValueOrDefault(r.KpiCode).Name ?? "", r.Target, units.GetValueOrDefault(r.KpiCode).Unit ?? "")).ToList();
    }

    /// <summary>Mốc trọn tháng của từng khu vực (theo chuyên viên đang phụ trách) trong phạm vi người xem. Chỉ xem, không ai sửa (BR-114).</summary>
    public async Task<IReadOnlyList<BaselineRow>> PreviewBaselinesAsync(UserScope s, int year, int month)
    {
        var (_, end) = BaselineService.MonthRange(year, month);
        var reps = await scope.Reps(s).AsNoTracking().OrderBy(u => u.FullName)
            .Select(u => new
            {
                u.Id, u.FullName, Branch = u.Branch != null ? u.Branch.Name : "",
                Area = db.SalesAreaAssignments.Where(a => a.RepId == u.Id && a.ToDate == null).OrderBy(a => a.Role).Select(a => a.SalesArea.Name).FirstOrDefault(),
            }).ToListAsync();
        var list = new List<BaselineRow>();
        foreach (var r in reps)
        {
            var b = await baselines.ForRepAsync(r.Id, year, month, end);
            list.Add(new(r.Id, r.FullName, r.Branch, r.Area, b?.Revenue, b?.Quantity, b?.Source));
        }
        return list.OrderBy(x => x.Branch).ThenBy(x => x.Area ?? x.RepName).ToList();
    }
}
