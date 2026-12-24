using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Một chuyên viên trên bảng xếp loại tháng. Rank null: chuyên viên mới (BR-146) hoặc chưa có điểm. RankDelta = hạng tháng trước − hạng tháng này.</summary>
public sealed record RankRow(Guid RepId, string Name, string Branch, int? Rank, int? RankDelta, decimal? Total, string? Grade,
    IReadOnlyDictionary<string, decimal?> Scores, bool IsNewRep, int? BranchId = null, int WorkingDays = 0, bool IsFinal = false);

/// <summary>Điểm phân hiệu = trung bình có trọng số ngày làm việc của chuyên viên không mới (BR-110).</summary>
public sealed record BranchRankRow(int BranchId, string Name, decimal? Score, int Reps, int? Rank);

public sealed record MonthBoard(IReadOnlyList<RankRow> Rows, IReadOnlyList<BranchRankRow> Branches, IReadOnlyDictionary<string, int> GradeCounts, bool IsFinal, DateOnly? AsOf,
    IReadOnlyList<KpiColumn> Kpis);

/// <summary>Một cột KPI trên ma trận: mã (nội bộ, không hiện), tên, nhóm, trọng số.</summary>
public sealed record KpiColumn(string Code, string Name, KpiGroup Group, int Weight);

/// <summary>Một chuyên viên trên bảng năm: điểm 12 tháng, điểm năm (BR-110), tháng tốt nhất, kém nhất (số tháng 1..12).</summary>
public sealed record YearRow(Guid RepId, string Name, string Branch, int? BranchId, IReadOnlyList<decimal?> Months, decimal? YearScore, int? BestMonth, int? WorstMonth, bool IsNewRep);

public sealed record YearBranchRow(int BranchId, string Name, IReadOnlyList<decimal?> Months, decimal? YearScore);

/// <summary>Lũy kế doanh thu từ 1/1 tới AsOf so với cùng kỳ năm trước trên cùng tập điểm bán (BR-110). Không phải "chỉ tiêu năm" (BR-114).</summary>
public sealed record CumulativeRevenue(DateOnly AsOf, decimal Revenue, decimal LastYear)
{
    public decimal? PctVsLastYear => LastYear > 0 ? Math.Round(Revenue / LastYear * 100, 1) : null;
}

public sealed record YearBoard(IReadOnlyList<YearRow> Rows, IReadOnlyList<YearBranchRow> Branches, CumulativeRevenue? Cumulative);

/// <summary>
/// Đọc điểm KPI đã lưu (KpiMonthlyScore, KpiResult) cho màn Xếp loại & KPI, hồ sơ chuyên viên, Tổng quan. Không tính lại: số tạm tính do KpiJob ghi (BR-116).
/// Gọi KpiAccess.CanViewScores trước; không có quyền thì trả bảng rỗng (BR-118). Phạm vi chuyên viên theo ScopeService (BR-53).
/// </summary>
public class KpiReadService(AppDbContext db, ScopeService scope, KpiAccess access, IClock clock)
{
    private sealed record ScoreRow(Guid RepId, string Name, int? BranchId, string Branch, int Year, int Month, decimal? Total, string? Grade, int WorkingDays, bool IsNewRep, bool IsFinal, DateOnly AsOf);

    private IQueryable<ScoreRow> Scores(UserScope s, int? branchId, int year, int? month) =>
        from k in db.KpiMonthlyScores.AsNoTracking()
        join u in scope.Users(s) on k.RepId equals u.Id
        where (branchId == null || u.BranchId == branchId) && k.Year == year && (month == null || k.Month == month)
        select new ScoreRow(k.RepId, u.FullName, u.BranchId, u.Branch != null ? u.Branch.Name : "", k.Year, k.Month, k.TotalScore, k.Grade, k.WorkingDays, k.IsNewRep, k.IsFinal, k.AsOf);

    public async Task<IReadOnlyList<KpiColumn>> ColumnsAsync() =>
        await db.KpiDefinitions.AsNoTracking().Where(k => k.IsActive).OrderBy(k => k.SortOrder).Select(k => new KpiColumn(k.Code, k.Name, k.Group, k.Weight)).ToListAsync();

    public async Task<MonthBoard> MonthBoardAsync(UserScope s, int year, int month, int? branchId, string? grade)
    {
        var cols = await ColumnsAsync();
        if (!access.CanViewScores(s)) return new([], [], new Dictionary<string, int>(), false, null, cols);
        var rows = await Scores(s, branchId, year, month).ToListAsync();
        var prevMonth = new DateOnly(year, month, 1).AddMonths(-1);
        var prev = Ranks(await Scores(s, branchId, prevMonth.Year, prevMonth.Month).ToListAsync());
        var now = Ranks(rows);
        var ids = rows.Select(r => r.RepId).ToList();
        var results = (await db.KpiResults.AsNoTracking().Where(r => r.Year == year && r.Month == month && ids.Contains(r.RepId)).Select(r => new { r.RepId, r.KpiCode, r.Score }).ToListAsync())
            .ToLookup(r => r.RepId);

        var all = rows.Select(r =>
        {
            int? rank = now.TryGetValue(r.RepId, out var n) ? n : null;
            int? delta = rank is { } a && prev.TryGetValue(r.RepId, out var b) ? b - a : null;
            return new RankRow(r.RepId, r.Name, r.Branch, rank, delta, r.Total, r.Grade, results[r.RepId].ToDictionary(x => x.KpiCode, x => x.Score), r.IsNewRep, r.BranchId, r.WorkingDays, r.IsFinal);
        }).OrderBy(r => r.Rank ?? int.MaxValue).ThenByDescending(r => r.Total ?? -1).ThenBy(r => r.Name).ToList();

        var counts = new[] { "A", "B", "C", "D" }.ToDictionary(g => g, g => all.Count(r => r.Grade == g));
        var shown = string.IsNullOrEmpty(grade) ? all : all.Where(r => r.Grade == grade).ToList();
        return new(shown, BranchRanks(all), counts, all.Count > 0 && all.All(r => r.IsFinal), rows.Count > 0 ? rows.Max(r => r.AsOf) : null, cols);
    }

    public async Task<YearBoard> YearBoardAsync(UserScope s, int year, int? branchId, DateOnly? asOf = null)
    {
        if (!access.CanViewScores(s)) return new([], [], null);
        var rows = await Scores(s, branchId, year, null).ToListAsync();
        var reps = rows.GroupBy(r => r.RepId).Select(g =>
        {
            var first = g.First();
            var months = Enumerable.Range(1, 12).Select(m => g.FirstOrDefault(x => x.Month == m)?.Total).ToList();
            var scored = g.Where(x => x.Total is not null).ToList();
            return new YearRow(g.Key, first.Name, first.Branch, first.BranchId, months, YearScore(g.Select(x => (x.Total, x.WorkingDays))),
                scored.Count > 0 ? scored.MaxBy(x => x.Total)!.Month : null, scored.Count > 0 ? scored.MinBy(x => x.Total)!.Month : null,
                g.OrderByDescending(x => x.Month).First().IsNewRep);
        }).OrderByDescending(r => r.YearScore ?? -1).ThenBy(r => r.Name).ToList();

        var branches = rows.Where(r => r.BranchId is not null).GroupBy(r => (Id: r.BranchId!.Value, r.Branch)).Select(g =>
        {
            var months = Enumerable.Range(1, 12).Select(m => BranchScore(g.Where(x => x.Month == m).Select(x => (x.Total, x.WorkingDays, x.IsNewRep)))).ToList();
            var yearScore = YearScore(Enumerable.Range(1, 12).Select(m => (months[m - 1], g.Where(x => x.Month == m && !x.IsNewRep && x.Total is not null).Sum(x => x.WorkingDays))));
            return new YearBranchRow(g.Key.Id, g.Key.Branch, months, yearScore);
        }).OrderByDescending(b => b.YearScore ?? -1).ToList();

        return new(reps, branches, await CumulativeAsync(s, year, branchId, asOf));
    }

    /// <summary>Lũy kế doanh thu 1/1..asOf so với cùng kỳ năm trước, trên các điểm bán đang giao cho chuyên viên trong phạm vi (BR-110). Chỉ ngày đã qua (BR-222).</summary>
    public async Task<CumulativeRevenue?> CumulativeAsync(UserScope s, int year, int? branchId, DateOnly? asOf = null)
    {
        var yesterday = clock.BusinessDate(clock.UtcNow).AddDays(-1);
        var end = asOf ?? (yesterday < new DateOnly(year, 12, 31) ? yesterday : new DateOnly(year, 12, 31));
        var start = new DateOnly(year, 1, 1);
        if (end < start) return null;
        var reps = scope.Users(s).Where(u => branchId == null || u.BranchId == branchId).Select(u => u.Id);
        var outlets = scope.Outlets(s).Where(o => o.AssignedRepId != null && reps.Contains(o.AssignedRepId.Value)).Select(o => o.Id);
        var lines = SalesQuery.ValidLines(db).Where(l => outlets.Contains(l.Visit.OutletId));
        var (lyStart, lyEnd) = (start.AddYears(-1), end.AddYears(-1));
        var now = await lines.Where(l => l.Visit.BusinessDate >= start && l.Visit.BusinessDate <= end).SumAsync(l => (decimal?)l.Amount) ?? 0;
        var ly = await lines.Where(l => l.Visit.BusinessDate >= lyStart && l.Visit.BusinessDate <= lyEnd).SumAsync(l => (decimal?)l.Amount) ?? 0;
        return new(end, now, ly);
    }

    /// <summary>Điểm một chuyên viên các tháng trong năm (xu hướng ở hồ sơ, A23).</summary>
    public async Task<IReadOnlyList<(int Year, int Month, decimal? Total)>> TrendAsync(UserScope s, Guid repId, DateOnly lastMonth, int months)
    {
        if (!await access.CanViewScoresAsync(s, repId)) return [];
        var from = lastMonth.AddMonths(-(months - 1));
        var (fromKey, toKey) = (from.Year * 12 + from.Month, lastMonth.Year * 12 + lastMonth.Month);
        var rows = await db.KpiMonthlyScores.AsNoTracking().Where(k => k.RepId == repId && k.Year * 12 + k.Month >= fromKey && k.Year * 12 + k.Month <= toKey)
            .Select(k => new { k.Year, k.Month, k.TotalScore }).ToListAsync();
        return Enumerable.Range(0, months).Select(i => from.AddMonths(i))
            .Select(d => (d.Year, d.Month, rows.FirstOrDefault(r => r.Year == d.Year && r.Month == d.Month)?.TotalScore)).ToList();
    }

    /// <summary>Điểm tháng, 12 KPI và điểm 3 nhóm của một chuyên viên (hồ sơ, A23). Null khi không có quyền xem điểm hoặc chưa tính.</summary>
    public async Task<RepMonthKpi?> RepMonthAsync(UserScope s, Guid repId, int year, int month)
    {
        if (!await access.CanViewScoresAsync(s, repId)) return null;
        var score = await db.KpiMonthlyScores.AsNoTracking().SingleOrDefaultAsync(k => k.RepId == repId && k.Year == year && k.Month == month);
        if (score is null) return null;
        var defs = await db.KpiDefinitions.AsNoTracking().OrderBy(k => k.SortOrder).ToListAsync();
        var results = await db.KpiResults.AsNoTracking().Where(r => r.RepId == repId && r.Year == year && r.Month == month).ToDictionaryAsync(r => r.KpiCode);
        var lines = defs.Select(d => results.TryGetValue(d.Code, out var r)
            ? new RepKpiLine(d.Code, d.Name, d.Group, d.Unit, d.IsActive, r.Actual, r.Target, r.Score, r.MissingReason, r.TargetSource)
            : new RepKpiLine(d.Code, d.Name, d.Group, d.Unit, d.IsActive, null, null, null, null, null)).ToList();
        var groups = JsonSerializer.Deserialize<Dictionary<string, decimal?>>(score.GroupScores) ?? [];
        int? rank = null;
        if (!score.IsNewRep && score.TotalScore is not null)
        {
            var peers = await db.KpiMonthlyScores.AsNoTracking().Where(k => k.Year == year && k.Month == month && !k.IsNewRep && k.TotalScore != null)
                .Where(k => scope.Users(s).Any(u => u.Id == k.RepId)).Select(k => k.TotalScore).ToListAsync();
            rank = peers.Count(p => p > score.TotalScore) + 1;
        }
        return new(score.TotalScore, score.Grade, score.IsFinal, score.AsOf, score.IsNewRep, rank,
            groups.GetValueOrDefault(nameof(KpiGroup.Result)), groups.GetValueOrDefault(nameof(KpiGroup.Activity)), groups.GetValueOrDefault(nameof(KpiGroup.Discipline)), lines);
    }

    /// <summary>Hạng theo tổng điểm giảm dần, bỏ chuyên viên mới và người chưa có điểm (BR-146). Bằng điểm thì cùng hạng.</summary>
    private static Dictionary<Guid, int> Ranks(IEnumerable<ScoreRow> rows)
    {
        var list = rows.Where(r => !r.IsNewRep && r.Total is not null).OrderByDescending(r => r.Total).ToList();
        return list.ToDictionary(r => r.RepId, r => list.Count(x => x.Total > r.Total) + 1);
    }

    private static List<BranchRankRow> BranchRanks(IReadOnlyList<RankRow> rows)
    {
        var list = rows.Where(r => r.BranchId is not null).GroupBy(r => (Id: r.BranchId!.Value, r.Branch))
            .Select(g => (g.Key.Id, g.Key.Branch, Score: BranchScore(g.Select(r => (r.Total, r.WorkingDays, r.IsNewRep))), Reps: g.Count())).ToList();
        return list.Select(b => new BranchRankRow(b.Id, b.Branch, b.Score, b.Reps, b.Score is { } sc ? list.Count(x => x.Score > sc) + 1 : null))
            .OrderBy(b => b.Rank ?? int.MaxValue).ThenBy(b => b.Name).ToList();
    }

    /// <summary>Điểm năm = Σ(điểm tháng × ngày làm việc) / Σ ngày làm việc của các tháng có điểm (BR-110). Làm tròn 2 số lẻ.</summary>
    public static decimal? YearScore(IEnumerable<(decimal? Score, int WorkingDays)> months)
    {
        var list = months.Where(m => m.Score is not null && m.WorkingDays > 0).ToList();
        var days = list.Sum(m => m.WorkingDays);
        return days == 0 ? null : Math.Round(list.Sum(m => m.Score!.Value * m.WorkingDays) / days, 2, MidpointRounding.AwayFromZero);
    }

    /// <summary>Điểm phân hiệu = trung bình có trọng số ngày làm việc của chuyên viên không mới (BR-110, BR-146).</summary>
    public static decimal? BranchScore(IEnumerable<(decimal? Total, int WorkingDays, bool IsNewRep)> reps) =>
        YearScore(reps.Where(r => !r.IsNewRep).Select(r => (r.Total, r.WorkingDays)));
}

/// <summary>Một KPI của một chuyên viên trong tháng, cho hồ sơ (A23).</summary>
public sealed record RepKpiLine(string Code, string Name, KpiGroup Group, string Unit, bool IsActive, decimal? Actual, decimal? Target, decimal? Score, string? MissingReason, string? TargetSource);

public sealed record RepMonthKpi(decimal? Total, string? Grade, bool IsFinal, DateOnly AsOf, bool IsNewRep, int? Rank, decimal? Result, decimal? Activity, decimal? Discipline, IReadOnlyList<RepKpiLine> Lines);

/// <summary>Chữ tiếng Việt cho KPI trên giao diện (glossary.md): tên nhóm, lý do chưa chấm, màu ô điểm.</summary>
public static class KpiLabels
{
    public static string Group(KpiGroup g) => g switch { KpiGroup.Result => "Kết quả", KpiGroup.Activity => "Hoạt động", _ => "Kỷ luật" };

    public static string GradeText(string? g) => g switch { "A" => "Tốt, từ 90", "B" => "Khá, 75 đến 89", "C" => "Cần cố gắng, 60 đến 74", "D" => "Cần kèm, dưới 60", _ => "" };

    /// <summary>Vì sao KPI chưa có điểm (BR-183).</summary>
    public static string Missing(string? reason) => reason switch
    {
        KpiMissing.NoBaseline => "Chưa đủ dữ liệu: cần hết 1 tháng",
        KpiMissing.AwaitingSettlement => "Chờ đối chiếu tháng được duyệt",
        KpiMissing.NoNewProduct => "Không có sản phẩm mới",
        KpiMissing.NoDepartmentCoverage => "Toàn phòng chưa có điểm mua sản phẩm mới",
        KpiMissing.NoWorkingDays => "Chưa có ngày làm việc",
        KpiMissing.NoOutlets => "Chưa được giao điểm bán",
        _ => "Chưa có",
    };

    public static string TargetSource(string? source) => source switch
    {
        KpiTargetSource.SameMonthLastYear => "Mốc so sánh: cùng kỳ năm trước, phần mềm tự tính",
        KpiTargetSource.Last3MonthAverage => "Mốc so sánh: bình quân 3 tháng, phần mềm tự tính",
        KpiTargetSource.DepartmentAverage => "Trung bình toàn phòng",
        KpiTargetSource.RepOverride => "Mục tiêu riêng",
        _ => "Mục tiêu chung",
    };

    /// <summary>Lớp màu ô điểm như mẫu thiết kế: từ 100, 85–99, 70–84, 55–69, dưới 55.</summary>
    public static string Heat(decimal? score) => score switch { null => "hm0", >= 100 => "hm5", >= 85 => "hm4", >= 70 => "hm3", >= 55 => "hm2", _ => "hm1" };

    public static string Number(decimal? v, string format = "#,##0.##") => v is { } x ? x.ToString(format, System.Globalization.CultureInfo.GetCultureInfo("vi-VN")) : "–";
}
