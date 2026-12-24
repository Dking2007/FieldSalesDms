using System.Text.Json;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Lưu, chốt, tính lại KPI tháng (BR-116). Số tạm tính do KpiJob ghi hằng đêm; M7 gọi FinalizeMonthAsync khi chốt sổ.</summary>
public partial class KpiService
{
    /// <summary>
    /// Đo → chấm → ghi 12 KpiResult và 1 KpiMonthlyScore của chuyên viên. Tháng đã chốt (IsFinal) thì trả bản đã lưu, không ghi gì (BR-116).
    /// Một SaveChanges cho mỗi chuyên viên.
    /// </summary>
    public async Task<KpiMonthlyScore> ComputeAsync(Guid repId, int year, int month, DateOnly asOf, CancellationToken ct = default)
    {
        var score = await db.KpiMonthlyScores.SingleOrDefaultAsync(x => x.RepId == repId && x.Year == year && x.Month == month, ct);
        if (score is { IsFinal: true }) return score;

        var measures = await MeasureAsync(repId, year, month, asOf, ct);
        var defs = await db.KpiDefinitions.AsNoTracking().ToDictionaryAsync(k => k.Code, ct);
        var results = await db.KpiResults.Where(x => x.RepId == repId && x.Year == year && x.Month == month).ToDictionaryAsync(x => x.KpiCode, ct);
        foreach (var m in measures)
        {
            if (!results.TryGetValue(m.Code, out var r))
                db.KpiResults.Add(results[m.Code] = r = new KpiResult { RepId = repId, Year = year, Month = month, KpiCode = m.Code });
            (r.Actual, r.Target, r.TargetSource, r.MissingReason) = (m.Actual, m.Target, m.TargetSource, m.MissingReason);
            r.Score = KpiFormulas.Score(m.Actual, m.Target);
        }

        if (score is null) db.KpiMonthlyScores.Add(score = new KpiMonthlyScore { RepId = repId, Year = year, Month = month });
        var start = await db.Users.AsNoTracking().Where(u => u.Id == repId).Select(u => u.StartDate).SingleAsync(ct);
        var newRepDays = await settings.GetIntAsync("NewRepDays", 60);
        score.WorkingDays = (await baselines.GetWorkDaysAsync(repId, year, month, asOf)).WorkingDays;
        score.AsOf = asOf;
        score.ComputedAtUtc = clock.UtcNow;
        score.IsNewRep = start is { } sd && asOf.DayNumber - sd.DayNumber < newRepDays;
        await ApplyTotalAsync(score, results.Values, defs);
        await db.SaveChangesAsync(ct);
        return score;
    }

    /// <summary>Tên M7 dùng khi duyệt đối chiếu tháng: tính lại với asOf = min(cuối tháng, hôm qua giờ Việt Nam).</summary>
    public Task RecomputeAsync(Guid repId, int year, int month, CancellationToken ct)
    {
        var (_, end) = BaselineService.MonthRange(year, month);
        var yesterday = clock.BusinessDate(clock.UtcNow).AddDays(-1);
        return ComputeAsync(repId, year, month, end < yesterday ? end : yesterday, ct);
    }

    /// <summary>Chuyên viên có thời gian làm việc giao với tháng (kể cả nghỉ giữa tháng).</summary>
    public async Task<IReadOnlyList<Guid>> RepsForMonthAsync(int year, int month, CancellationToken ct = default)
    {
        var (start, end) = BaselineService.MonthRange(year, month);
        return await db.Users.AsNoTracking()
            .Where(u => db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == AppRoles.Rep)))
            .Where(u => (u.StartDate == null || u.StartDate <= end) && (u.EndDate == null || u.EndDate >= start))
            .OrderBy(u => u.Id).Select(u => u.Id).ToListAsync(ct);
    }

    /// <summary>Tính tháng cho mọi chuyên viên. Lỗi ở một người ghi log rồi làm tiếp người sau. Trả số người đã tính.</summary>
    public async Task<int> ComputeMonthForAllAsync(int year, int month, DateOnly asOf, CancellationToken ct = default)
    {
        var done = 0;
        foreach (var rep in await RepsForMonthAsync(year, month, ct))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                await ComputeAsync(rep, year, month, asOf, ct);
                done++;
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                log.LogError(e, "KPI {Year}-{Month} của chuyên viên {Rep} hỏng, bỏ qua", year, month, rep);
            }
            finally
            {
                DetachKpiEntries(); // không giữ hàng trăm dòng trong bộ theo dõi; không Clear vì JobRunner còn giữ dòng JobRun
            }
        }
        return done;
    }

    /// <summary>
    /// Chấm lại mọi tháng chưa chốt theo trọng số, bật/tắt và mục tiêu chung hiện tại (gọi sau khi Trưởng phòng sửa ở A25, BR-111).
    /// Không đo lại: thực tế và mốc giữ như lần tính gần nhất; dòng dùng mục tiêu chung lấy mục tiêu mới. Tháng đã chốt không đổi (BR-116).
    /// </summary>
    public async Task<int> RecomputeOpenMonthsAsync(CancellationToken ct = default)
    {
        var defs = await db.KpiDefinitions.AsNoTracking().ToDictionaryAsync(k => k.Code, ct);
        var scores = await db.KpiMonthlyScores.Where(x => !x.IsFinal).ToListAsync(ct);
        var results = (await db.KpiResults.Where(r => !r.IsFinal && db.KpiMonthlyScores.Any(m => !m.IsFinal && m.RepId == r.RepId && m.Year == r.Year && m.Month == r.Month)).ToListAsync(ct))
            .ToLookup(r => (r.RepId, r.Year, r.Month));
        foreach (var score in scores)
        {
            var rows = results[(score.RepId, score.Year, score.Month)].ToList();
            foreach (var r in rows.Where(r => r.TargetSource == KpiTargetSource.Default && defs.ContainsKey(r.KpiCode)))
            {
                r.Target = defs[r.KpiCode].DefaultTarget;
                r.Score = KpiFormulas.Score(r.Actual, r.Target);
            }
            await ApplyTotalAsync(score, rows, defs);
        }
        await db.SaveChangesAsync(ct);
        DetachKpiEntries();
        return scores.Count;
    }

    /// <summary>Tính lần cuối với asOf = cuối tháng rồi chốt (BR-116). M7 gọi qua KpiMonthClosedHandler trong giao dịch chốt sổ.</summary>
    public async Task FinalizeMonthAsync(int year, int month, CancellationToken ct)
    {
        var (_, end) = BaselineService.MonthRange(year, month);
        await ComputeMonthForAllAsync(year, month, end, ct);
        await db.KpiResults.Where(r => r.Year == year && r.Month == month).ExecuteUpdateAsync(x => x.SetProperty(r => r.IsFinal, true), ct);
        await db.KpiMonthlyScores.Where(r => r.Year == year && r.Month == month).ExecuteUpdateAsync(x => x.SetProperty(r => r.IsFinal, true), ct);
    }

    /// <summary>Mở lại sổ tháng (BR-76): bỏ chốt để lần tính sau ghi đè.</summary>
    public async Task UnfinalizeMonthAsync(int year, int month, CancellationToken ct)
    {
        await db.KpiResults.Where(r => r.Year == year && r.Month == month).ExecuteUpdateAsync(x => x.SetProperty(r => r.IsFinal, false), ct);
        await db.KpiMonthlyScores.Where(r => r.Year == year && r.Month == month).ExecuteUpdateAsync(x => x.SetProperty(r => r.IsFinal, false), ct);
    }

    /// <summary>Tháng này đã chốt KPI chưa (có ít nhất một dòng IsFinal).</summary>
    public Task<bool> IsMonthFinalAsync(int year, int month, CancellationToken ct = default) =>
        db.KpiMonthlyScores.AnyAsync(x => x.Year == year && x.Month == month && x.IsFinal, ct);

    public Task<bool> IsRepMonthFinalAsync(Guid repId, int year, int month, CancellationToken ct = default) =>
        db.KpiMonthlyScores.AnyAsync(x => x.RepId == repId && x.Year == year && x.Month == month && x.IsFinal, ct);

    private async Task ApplyTotalAsync(KpiMonthlyScore score, IEnumerable<KpiResult> rows, IReadOnlyDictionary<string, KpiDefinition> defs)
    {
        var items = rows.Where(r => defs.ContainsKey(r.KpiCode)).Select(r => (defs[r.KpiCode].Group, r.Score, defs[r.KpiCode].Weight, defs[r.KpiCode].IsActive)).ToList();
        score.TotalScore = KpiFormulas.Total(items.Select(x => (x.Score, x.Weight, x.IsActive)));
        score.Grade = KpiFormulas.Grade(score.TotalScore, await settings.GetIntListAsync("KpiGradeThresholds", [90, 75, 60]));
        score.GroupScores = JsonSerializer.Serialize(KpiFormulas.GroupScores(items).ToDictionary(kv => kv.Key.ToString(), kv => kv.Value));
    }

    private void DetachKpiEntries()
    {
        foreach (var e in db.ChangeTracker.Entries().Where(e => e.Entity is KpiResult or KpiMonthlyScore or TravelDaySummary or LocationPing).ToList())
            e.State = EntityState.Detached;
    }
}
