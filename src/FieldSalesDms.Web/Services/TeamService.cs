using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>ProvinceId 0 là chưa có phân hiệu. Attention: vì sao nên xem người này trước, trống là không có gì.</summary>
public record TeamMember(Guid Id, string FullName, string Phone, int ProvinceId, string Province, string Branch, string? Area, IReadOnlyList<string> Attention)
{
    /// <summary>Tháng này so với cả tháng cùng kỳ năm trước.</summary>
    public SalesPace Pace { get; init; } = new(0, 0, 0, []);
    public int TodayVisits { get; init; }
    /// <summary>Số bao 7 ngày làm việc gần nhất, ngày cuối là ngày làm việc mới nhất (thường là hôm nay).</summary>
    public IReadOnlyList<(DateOnly Day, int Qty)> Days { get; init; } = [];
    public int TodayQty { get; init; }
    public bool LowStock { get; init; }
    /// <summary>Xếp loại tháng gần nhất đã có điểm.</summary>
    public string? Grade { get; init; }

    /// <summary>Chữ viết tắt trên ảnh đại diện: chữ đầu của họ và tên.</summary>
    public string Initials => InitialsOf(FullName);
    /// <remarks>Bỏ chữ không bắt đầu bằng chữ cái, ví dụ "(demo)".</remarks>
    public static string InitialsOf(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => char.IsLetter(w[0])).ToArray() is { Length: > 0 } w ? string.Concat(new[] { w[0], w[^1] }.Take(w.Length).Select(x => char.ToUpperInvariant(x[0]))) : "?";
}

/// <summary>Danh sách chuyên viên cho Trưởng phòng (BR-217).</summary>
// shortcut: lọc trong bộ nhớ, đủ cho vài trăm người
public class TeamService(AppDbContext db, ScopeService scope, ReportService reports, StockService stock, SettingService settings, IClock clock)
{
    public const int FirstLook = 6, WeekDays = 7;

    /// <summary>Lọc theo tình trạng (tham số loc); mục đầu là không lọc.</summary>
    public static readonly IReadOnlyList<(string Slug, string Title, Func<TeamMember, bool> Match)> Filters =
    [
        ("", "Tất cả", _ => true), ("can-de-y", "Cần để ý", m => m.Attention.Count > 0), ("chua-ban", "Hôm nay chưa bán", m => m.TodayQty == 0), ("sap-het", "Sắp hết hàng", m => m.LowStock),
        .. new[] { "A", "B", "C", "D" }.Select(g => (g, "Loại " + g, (Func<TeamMember, bool>)(m => m.Grade == g))),
    ];

    public async Task<List<TeamMember>> AllAsync(UserScope s)
    {
        var now = clock.UtcNow;
        var today = clock.BusinessDate(now);
        var areas = (await db.SalesAreaAssignments.Where(SalesAreaService.ActiveOn(today)).Select(a => new { a.RepId, a.SalesArea.Name }).ToListAsync()).ToLookup(a => a.RepId, a => a.Name);
        var month = Period.Of(PeriodKind.Month, today);
        var days = new List<DateOnly>();
        for (var d = today; days.Count < WeekDays; d = d.AddDays(-1)) if (WorkCalendar.IsWorkingDay(d)) days.Insert(0, d);
        var ly = month.SameLastYear();
        var daily = (await reports.DailyByRepAsync(s, days[0] < month.From ? days[0] : month.From, today)).ToLookup(x => x.RepId);
        var lastYear = (await reports.DailyByRepAsync(s, ly.From, ly.To)).GroupBy(x => x.RepId).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty));
        var visits = await SalesQuery.ValidVisits(scope.ByRep(s, db.Visits)).Where(v => v.BusinessDate == today).GroupBy(v => v.RepId).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var cover = (await stock.GetFlowAsync(s, today, today)).GroupBy(f => f.RepId).ToDictionary(g => g.Key, g => (Held: g.Sum(f => f.Current), Daily: g.Sum(f => f.AvgDaily28)));
        var lowDays = await settings.GetIntAsync("LowStockDays", 5);
        var grades = (await scope.ByRep(s, db.KpiMonthlyScores).Where(k => k.Grade != null).Select(k => new { k.RepId, k.Year, k.Month, k.Grade }).ToListAsync())
            .GroupBy(k => k.RepId).ToDictionary(g => g.Key, g => g.MaxBy(k => k.Year * 12 + k.Month)!.Grade);
        // Ngày nghỉ, ngày đi nhận hàng theo kế hoạch thì chưa có phiếu là bình thường
        var notSelling = (await scope.ByRep(s, db.WeeklyPlans).Where(p => p.Days.Any(d => d.Date == today && d.DayType != PlanDayType.Field)).Select(p => p.RepId).ToListAsync()).ToHashSet();
        var expectSales = WorkCalendar.IsWorkingDay(today) && clock.ToLocal(now).Hour >= 10;
        var (passed, total) = (WorkCalendar.Count(month.From, today), WorkCalendar.Count(month.From, month.To));

        return (await scope.Reps(s).AsNoTracking().Include(u => u.Branch!.Province).OrderBy(u => u.FullName).ToListAsync()).Select(u =>
        {
            var area = areas[u.Id].FirstOrDefault();
            var sold = daily[u.Id].GroupBy(x => x.Date).ToDictionary(g => g.Key, g => g.Sum(x => x.Qty));
            var pace = new SalesPace(sold.Where(x => x.Key >= month.From).Sum(x => x.Value), lastYear.GetValueOrDefault(u.Id), (decimal)passed / total, []);
            var low = cover.TryGetValue(u.Id, out var c) && c.Daily > 0 && c.Held / c.Daily < lowDays;
            List<string> attention = [];
            if (u.Status == AccountStatus.PendingHandover) attention.Add("Chờ bàn giao máy");
            if (area is null) attention.Add("Chưa có khu vực");
            if (expectSales && u.Status == AccountStatus.Active && !visits.ContainsKey(u.Id) && !notSelling.Contains(u.Id)) attention.Add("Hôm nay chưa có phiếu");
            if (passed >= 3 && pace.ProjectedPct is < 85) attention.Add($"Bằng {pace.ProjectedPct}% cùng kỳ"); // vài ngày đầu tháng chưa đủ để so
            if (low) attention.Add("Sắp hết hàng");
            return new TeamMember(u.Id, u.FullName, u.UserName!, u.Branch?.ProvinceId ?? 0, u.Branch?.Province.Name ?? "Chưa có phân hiệu", u.Branch?.Name ?? "", area, attention)
            {
                Pace = pace, TodayVisits = visits.GetValueOrDefault(u.Id), TodayQty = sold.GetValueOrDefault(today), Days = [.. days.Select(d => (d, sold.GetValueOrDefault(d)))],
                LowStock = low, Grade = grades.GetValueOrDefault(u.Id),
            };
        }).ToList();
    }

    /// <summary>Chưa lọc gì thì chỉ hiện vài người nên xem trước, không liệt kê hết.</summary>
    public static List<TeamMember> Pick(IReadOnlyList<TeamMember> all, int? provinceId, bool attentionOnly, string? q, string? filter = null)
    {
        var tokens = TextSearch.Tokens(q);
        var match = Filters.FirstOrDefault(f => f.Slug == (filter ?? "")).Match;
        if (provinceId is null && !attentionOnly && string.IsNullOrEmpty(filter) && tokens.Count == 0)
            return all.OrderByDescending(m => m.Attention.Count).ThenBy(m => m.Pace.ProjectedPct ?? int.MaxValue).Take(FirstLook).ToList();
        return all.Where(m => (provinceId is null || m.ProvinceId == provinceId) && (!attentionOnly || m.Attention.Count > 0) && (match is null || match(m))
            && TextSearch.Fold($"{m.FullName} {m.Phone} {m.Area}") is var text && tokens.All(text.Contains)).ToList();
    }
}
