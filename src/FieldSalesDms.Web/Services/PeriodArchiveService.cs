using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public enum PeriodLevel { Year, Quarter, Month, Week, Day }

/// <summary>Một kỳ của kho lưu trữ (A29). Chuỗi: "2026", "2026-Q4", "2026-11", "2026-W47" (tuần ISO), "2026-11-18".</summary>
public sealed record PeriodKey(PeriodLevel Level, int Year, int? Quarter = null, int? Month = null, int? IsoWeek = null, DateOnly? Day = null)
{
    public static PeriodKey OfMonth(int y, int m) => new(PeriodLevel.Month, y, (m - 1) / 3 + 1, m);

    public static PeriodKey? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var t = text.Trim().ToUpperInvariant();
        var inv = CultureInfo.InvariantCulture;
        if (t.Length == 4 && int.TryParse(t, NumberStyles.None, inv, out var y)) return Ok(y) ? new(PeriodLevel.Year, y) : null;
        if (t.Length == 7 && t[4] == '-' && t[5] == 'Q' && int.TryParse(t[..4], NumberStyles.None, inv, out y) && t[6] is >= '1' and <= '4' && Ok(y))
            return new(PeriodLevel.Quarter, y, t[6] - '0');
        if (t.Length is 7 or 8 && t[4] == '-' && t[5] == 'W' && int.TryParse(t[..4], NumberStyles.None, inv, out y) && int.TryParse(t[6..], NumberStyles.None, inv, out var w)
            && Ok(y) && w >= 1 && w <= ISOWeek.GetWeeksInYear(y))
            return new(PeriodLevel.Week, y, IsoWeek: w);
        if (t.Length is 6 or 7 && t[4] == '-' && int.TryParse(t[..4], NumberStyles.None, inv, out y) && int.TryParse(t[5..], NumberStyles.None, inv, out var m) && Ok(y) && m is >= 1 and <= 12)
            return OfMonth(y, m);
        if (DateOnly.TryParseExact(t, "yyyy-MM-dd", inv, DateTimeStyles.None, out var d) && Ok(d.Year)) return new(PeriodLevel.Day, d.Year, (d.Month - 1) / 3 + 1, d.Month, Day: d);
        return null;
        static bool Ok(int y) => y is >= 2000 and <= 2100;
    }

    public override string ToString() => Level switch
    {
        PeriodLevel.Year => $"{Year:0000}",
        PeriodLevel.Quarter => $"{Year:0000}-Q{Quarter}",
        PeriodLevel.Month => $"{Year:0000}-{Month:00}",
        PeriodLevel.Week => $"{Year:0000}-W{IsoWeek:00}",
        _ => Day!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
    };

    public string Label => Level switch
    {
        PeriodLevel.Year => $"Năm {Year}",
        PeriodLevel.Quarter => $"Quý {Quarter}/{Year}",
        PeriodLevel.Month => $"Tháng {Month:00}/{Year}",
        PeriodLevel.Week => $"Tuần {IsoWeek} ({Range.From:dd/MM}–{Range.To:dd/MM/yyyy})",
        _ => $"Ngày {Day:dd/MM/yyyy}",
    };

    public (DateOnly From, DateOnly To) Range => Level switch
    {
        PeriodLevel.Year => (new DateOnly(Year, 1, 1), new DateOnly(Year, 12, 31)),
        PeriodLevel.Quarter => (new DateOnly(Year, Quarter!.Value * 3 - 2, 1), MonthClose.LastDay(Year, Quarter.Value * 3)),
        PeriodLevel.Month => (new DateOnly(Year, Month!.Value, 1), MonthClose.LastDay(Year, Month.Value)),
        PeriodLevel.Week => (DateOnly.FromDateTime(ISOWeek.ToDateTime(Year, IsoWeek!.Value, DayOfWeek.Monday)), DateOnly.FromDateTime(ISOWeek.ToDateTime(Year, IsoWeek.Value, DayOfWeek.Sunday))),
        _ => (Day!.Value, Day.Value),
    };

    /// <summary>Các tháng (năm, tháng) mà kỳ chạm tới.</summary>
    public IReadOnlyList<(int Year, int Month)> Months
    {
        get
        {
            var (from, to) = Range;
            var list = new List<(int, int)>();
            for (var d = new DateOnly(from.Year, from.Month, 1); d <= to; d = d.AddMonths(1)) list.Add((d.Year, d.Month));
            return list;
        }
    }
}

public sealed record ArchiveNode(string Key, string Label, PeriodLevel Level, bool IsClosed, bool IsExpanded, int Reps, int Quantity, IReadOnlyList<ArchiveNode> Children);

/// <summary>Một chuyên viên trong kỳ. Grade chỉ có ở kỳ tháng và khi người xem có quyền xem điểm KPI (BR-118).</summary>
public sealed record RepPeriodRow(Guid RepId, string Name, int? BranchId, string BranchName, int DaysWorked, int Visits, int Quantity, decimal Revenue, int NewOutlets, string? Grade);

public sealed record PeriodView(PeriodKey Key, bool IsClosed, bool HasClosedPart, bool ShowGrade, int Reps, int Visits, int Quantity, decimal Revenue, int NewOutlets,
    IReadOnlyList<RepPeriodRow> Rows, int TotalRows, int Page, int PageSize)
{
    public int Pages => Math.Max(1, (TotalRows + PageSize - 1) / PageSize);
}

public sealed record ContributionDoc(string Title, string Detail, string? Url);

/// <summary>Hồ sơ đóng góp của một chuyên viên trong kỳ: kết quả, việc đã làm, chứng từ.</summary>
public sealed record RepContribution(PeriodKey Key, RepPeriodRow Row, int AreasVisited, int ReturningOutlets, int MissingDocs, IReadOnlyList<ContributionDoc> Documents, bool IsClosed);

/// <summary>
/// Kho lưu trữ theo kỳ (A29). Tháng đã chốt sổ: đọc chỉ từ MonthClose.Snapshot (số cố định, phân hiệu lúc chốt). Tháng đang chạy: tính trực tiếp từ phiếu.
/// Quý, năm = cộng các tháng; tuần, ngày lấy RepDayRow của ảnh chụp cho phần thuộc tháng đã chốt, phần còn lại tính trực tiếp.
/// Phạm vi: Giám sát thấy người của phân hiệu mình (theo phân hiệu ghi trong ảnh chụp với tháng đã chốt); chuyên viên chỉ thấy mình.
/// </summary>
public class PeriodArchiveService(AppDbContext db, ScopeService scope, IClock clock)
{
    private sealed record Seg(int Year, int Month, DateOnly From, DateOnly To, MonthSnapshot? Snap, bool Whole);

    private async Task<List<Seg>> SegmentsAsync(PeriodKey key, CancellationToken ct)
    {
        var (from, to) = key.Range;
        var closed = await db.MonthCloses.AsNoTracking().Where(c => c.Status == MonthCloseStatus.Closed && c.Snapshot != null && c.Year >= from.Year && c.Year <= to.Year)
            .Select(c => new { c.Year, c.Month, c.Snapshot }).ToListAsync(ct);
        return key.Months.Select(m =>
        {
            var (mf, mt) = (new DateOnly(m.Year, m.Month, 1), MonthClose.LastDay(m.Year, m.Month));
            var (f, t) = (from > mf ? from : mf, to < mt ? to : mt);
            var json = closed.FirstOrDefault(c => c.Year == m.Year && c.Month == m.Month)?.Snapshot;
            return new Seg(m.Year, m.Month, f, t, json is null ? null : System.Text.Json.JsonSerializer.Deserialize<MonthSnapshot>(json, MonthCloseService.Json), f == mf && t == mt);
        }).ToList();
    }

    /// <summary>Số liệu từng chuyên viên của kỳ (đã lọc phạm vi và phân hiệu), chưa phân trang.</summary>
    private async Task<(List<RepPeriodRow> Rows, bool AllClosed, bool AnyClosed)> RowsAsync(UserScope s, PeriodKey key, int? branchId, Guid? onlyRep, CancellationToken ct)
    {
        var segs = await SegmentsAsync(key, ct);
        var acc = new Dictionary<Guid, RepPeriodRow>();
        var showGrade = key.Level == PeriodLevel.Month && s.Can(Perm.KpiView);
        void Add(RepPeriodRow r)
        {
            if (onlyRep is { } only && r.RepId != only) return;
            if (s.IsRep ? r.RepId != s.UserId : s.BranchIds is not null && (r.BranchId is not { } b || !s.BranchIds.Contains(b))) return;
            if (branchId is { } bid && r.BranchId != bid) return;
            acc[r.RepId] = acc.TryGetValue(r.RepId, out var a)
                ? a with { DaysWorked = a.DaysWorked + r.DaysWorked, Visits = a.Visits + r.Visits, Quantity = a.Quantity + r.Quantity, Revenue = a.Revenue + r.Revenue, NewOutlets = a.NewOutlets + r.NewOutlets,
                    Name = r.Name, BranchId = r.BranchId, BranchName = r.BranchName, Grade = r.Grade ?? a.Grade }
                : r;
        }
        foreach (var seg in segs.Where(x => x.Snap is not null))
        {
            var snap = seg.Snap!;
            if (seg.Whole)
                foreach (var r in snap.Reps.Where(r => r.Visits > 0 || r.Quantity > 0 || r.NewOutlets > 0))
                    Add(new RepPeriodRow(r.RepId, r.RepName, r.BranchId, r.BranchName, r.DaysWorked, r.Visits, r.Quantity, r.Revenue, r.NewOutlets, showGrade ? r.Grade : null));
            else
            {
                var info = snap.Reps.ToDictionary(r => r.RepId);
                foreach (var g in snap.Days.Where(d => d.Date >= seg.From && d.Date <= seg.To).GroupBy(d => d.RepId))
                {
                    var r = info.GetValueOrDefault(g.Key);
                    Add(new RepPeriodRow(g.Key, r?.RepName ?? "", r?.BranchId, r?.BranchName ?? "", g.Count(), g.Sum(d => d.Visits), g.Sum(d => d.Quantity), g.Sum(d => d.Revenue), g.Sum(d => d.NewOutlets), null));
                }
            }
        }
        var open = segs.Where(x => x.Snap is null).ToList();
        if (open.Count > 0)
        {
            var (from, to) = (open.Min(x => x.From), open.Max(x => x.To));
            var openMonths = open.Select(x => x.Year * 100 + x.Month).ToHashSet();
            var visits = await scope.ByRep(s, SalesQuery.ValidVisits(db.Visits)).AsNoTracking().Where(v => v.BusinessDate >= from && v.BusinessDate <= to)
                .Where(v => onlyRep == null || v.RepId == onlyRep)
                .Select(v => new { v.RepId, v.BusinessDate, Qty = v.Lines.Sum(l => l.Quantity), Amount = v.Lines.Sum(l => l.Amount) }).ToListAsync(ct);
            visits = visits.Where(v => openMonths.Contains(v.BusinessDate.Year * 100 + v.BusinessDate.Month)).ToList();
            var (startUtc, endUtc) = (clock.StartOfDayUtc(from), clock.StartOfDayUtc(to.AddDays(1)));
            var created = (await db.Outlets.AsNoTracking().Where(o => o.CreatedById != null && o.CreatedAtUtc >= startUtc && o.CreatedAtUtc < endUtc)
                    .Where(o => onlyRep == null || o.CreatedById == onlyRep).Select(o => new { RepId = o.CreatedById!.Value, o.CreatedAtUtc }).ToListAsync(ct))
                .Where(o => openMonths.Contains(clock.BusinessDate(o.CreatedAtUtc).Year * 100 + clock.BusinessDate(o.CreatedAtUtc).Month)).ToList();
            var ids = visits.Select(v => v.RepId).Union(created.Select(c => c.RepId)).Distinct().ToList();
            var users = await scope.Users(s).AsNoTracking().Where(u => ids.Contains(u.Id))
                .Select(u => new { u.Id, u.FullName, u.BranchId, Branch = u.Branch != null ? u.Branch.Name : "" }).ToDictionaryAsync(u => u.Id, ct);
            var grades = showGrade && open.Count == 1
                ? await db.KpiMonthlyScores.AsNoTracking().Where(k => ids.Contains(k.RepId) && k.Year == open[0].Year && k.Month == open[0].Month).ToDictionaryAsync(k => k.RepId, k => k.Grade, ct)
                : [];
            foreach (var id in ids.Where(users.ContainsKey))
            {
                var u = users[id];
                var v = visits.Where(x => x.RepId == id).ToList();
                Add(new RepPeriodRow(id, u.FullName, u.BranchId, u.Branch, v.Select(x => x.BusinessDate).Distinct().Count(), v.Count, v.Sum(x => x.Qty), v.Sum(x => x.Amount),
                    created.Count(c => c.RepId == id), grades.GetValueOrDefault(id)));
            }
        }
        return (acc.Values.ToList(), open.Count == 0, segs.Any(x => x.Snap is not null));
    }

    public async Task<PeriodView> GetPeriodAsync(UserScope s, PeriodKey key, int? branchId, string? search, int page, int pageSize, CancellationToken ct = default)
    {
        s.Require(Perm.ArchiveOpen, "Bạn không có quyền mở kho lưu trữ.");
        var (rows, allClosed, anyClosed) = await RowsAsync(s, key, branchId, null, ct);
        var vi = StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), true);
        var filtered = rows.Where(r => string.IsNullOrWhiteSpace(search) || r.Name.Contains(search.Trim(), StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(r => r.BranchName, vi).ThenByDescending(r => r.Quantity).ThenBy(r => r.Name, vi).ToList();
        page = Math.Max(1, page);
        return new PeriodView(key, allClosed, anyClosed, key.Level == PeriodLevel.Month && s.Can(Perm.KpiView), rows.Count, rows.Sum(r => r.Visits), rows.Sum(r => r.Quantity),
            rows.Sum(r => r.Revenue), rows.Sum(r => r.NewOutlets), filtered.Skip((page - 1) * pageSize).Take(pageSize).ToList(), filtered.Count, page, pageSize);
    }

    /// <summary>Cây năm → quý → tháng từ năm có phiếu đầu tiên đến năm nay. Chỉ mở sẵn năm và quý hiện tại.</summary>
    public async Task<IReadOnlyList<ArchiveNode>> GetTreeAsync(UserScope s, int? branchId, CancellationToken ct = default)
    {
        s.Require(Perm.ArchiveOpen, "Bạn không có quyền mở kho lưu trữ.");
        var today = clock.BusinessDate(clock.UtcNow);
        var first = await SalesQuery.ValidVisits(db.Visits).MinAsync(v => (DateOnly?)v.BusinessDate, ct) ?? today;
        var firstYear = Math.Max(first.Year, today.Year - 10);
        var closed = await db.MonthCloses.AsNoTracking().Where(c => c.Status == MonthCloseStatus.Closed && c.Snapshot != null).Select(c => new { c.Year, c.Month, c.Snapshot }).ToListAsync(ct);
        var reps = scope.Users(s).Where(u => branchId == null || u.BranchId == branchId).Select(u => u.Id);
        var live = (await SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => v.BusinessDate >= new DateOnly(firstYear, 1, 1) && reps.Contains(v.RepId))
                .GroupBy(v => new { v.BusinessDate.Year, v.BusinessDate.Month })
                .Select(g => new { g.Key.Year, g.Key.Month, Reps = g.Select(v => v.RepId).Distinct().Count(), Qty = g.Sum(v => v.Lines.Sum(l => l.Quantity)) }).ToListAsync(ct))
            .ToDictionary(x => (x.Year, x.Month));
        (int Reps, int Qty) MonthFig(int y, int m)
        {
            if (closed.FirstOrDefault(c => c.Year == y && c.Month == m) is { } c)
            {
                var snap = System.Text.Json.JsonSerializer.Deserialize<MonthSnapshot>(c.Snapshot!, MonthCloseService.Json)!;
                var rows = snap.Reps.Where(r => (r.Visits > 0 || r.Quantity > 0) && (s.IsRep ? r.RepId == s.UserId : s.BranchIds is null || r.BranchId is { } b && s.BranchIds.Contains(b))
                    && (branchId == null || r.BranchId == branchId)).ToList();
                return (rows.Count, rows.Sum(r => r.Quantity));
            }
            return live.TryGetValue((y, m), out var l) ? (l.Reps, l.Qty) : (0, 0);
        }
        var years = new List<ArchiveNode>();
        for (var y = today.Year; y >= firstYear; y--)
        {
            var quarters = new List<ArchiveNode>();
            for (var q = 4; q >= 1; q--)
            {
                var ms = new List<ArchiveNode>();
                for (var m = q * 3; m > q * 3 - 3; m--)
                {
                    if (new DateOnly(y, m, 1) > today) continue;
                    var (r, qty) = MonthFig(y, m);
                    ms.Add(new ArchiveNode(PeriodKey.OfMonth(y, m).ToString(), $"Tháng {m}", PeriodLevel.Month, closed.Any(c => c.Year == y && c.Month == m), false, r, qty, []));
                }
                if (ms.Count == 0) continue;
                var cur = y == today.Year && q == (today.Month - 1) / 3 + 1;
                quarters.Add(new ArchiveNode($"{y}-Q{q}", $"Quý {q}", PeriodLevel.Quarter, ms.Count == 3 && ms.All(x => x.IsClosed), cur, ms.Max(x => x.Reps), ms.Sum(x => x.Quantity), ms));
            }
            years.Add(new ArchiveNode($"{y}", $"Năm {y}", PeriodLevel.Year, quarters.Count == 4 && quarters.All(x => x.IsClosed), y == today.Year,
                quarters.Count == 0 ? 0 : quarters.Max(x => x.Reps), quarters.Sum(x => x.Quantity), quarters));
        }
        return years;
    }

    /// <summary>Hồ sơ đóng góp (A29 bảng bên phải). Null khi người xem không thấy chuyên viên này trong kỳ.</summary>
    public async Task<RepContribution?> GetContributionAsync(UserScope s, PeriodKey key, Guid repId, CancellationToken ct = default)
    {
        if (!s.IsRep) s.Require(Perm.ArchiveOpen, "Bạn không có quyền mở kho lưu trữ.");
        else if (repId != s.UserId) return null;
        var (rows, allClosed, _) = await RowsAsync(s, key, null, repId, ct);
        RepPeriodRow row;
        if (rows.FirstOrDefault() is { } r) row = r;
        else if (await scope.Users(s).AsNoTracking().Where(u => u.Id == repId).Select(u => new { u.FullName, u.BranchId, Branch = u.Branch != null ? u.Branch.Name : "" }).FirstOrDefaultAsync(ct) is { } u)
            row = new RepPeriodRow(repId, u.FullName, u.BranchId, u.Branch, 0, 0, 0, 0, 0, null);
        else return null;

        var segs = await SegmentsAsync(key, ct);
        int areas = 0, returning = 0, missing = 0;
        foreach (var seg in segs)
        {
            if (seg.Snap?.Reps.FirstOrDefault(x => x.RepId == repId) is { } sr && seg.Whole) (areas, returning, missing) = (areas + sr.AreasVisited, returning + sr.ReturningOutlets, missing + sr.MissingDocs);
            else if (seg.Snap is null)
                areas += await SalesQuery.ValidVisits(db.Visits).Where(v => v.RepId == repId && v.BusinessDate >= seg.From && v.BusinessDate <= seg.To).Select(v => v.Outlet.CommuneId).Distinct().CountAsync(ct);
        }

        var docs = new List<ContributionDoc>();
        var monthKeys = key.Months.Select(m => m.Year * 100 + m.Month).ToList();
        var sts = await db.MonthlySettlements.AsNoTracking().Where(x => x.RepId == repId && monthKeys.Contains(x.Year * 100 + x.Month)).OrderBy(x => x.Year).ThenBy(x => x.Month).ToListAsync(ct);
        foreach (var st in sts)
            docs.Add(new ContributionDoc($"Đối chiếu tháng {st.Month:00}/{st.Year}", SettlementText(st.Status) + (st.RepSignedAtUtc is { } at ? $", chuyên viên ký {clock.ToLocal(at):dd/MM}" : ""),
                s.IsRep ? $"/field/kiem-ke?thang={st.Year:0000}-{st.Month:00}" : $"/admin/cuoi-thang/doi-chieu/{st.Id}"));
        var counts = await db.StockCounts.AsNoTracking().Where(x => x.RepId == repId && monthKeys.Contains(x.Year * 100 + x.Month)).Select(x => new { x.Year, x.Month, x.SubmittedAtUtc, Signed = x.SignaturePhotoId != null }).ToListAsync(ct);
        foreach (var c in counts)
            docs.Add(new ContributionDoc($"Kiểm kê tháng {c.Month:00}/{c.Year}", $"Nộp {clock.ToLocal(c.SubmittedAtUtc):HH:mm dd/MM/yyyy}" + (c.Signed ? ", có chữ ký" : ""), null));
        var signed = await db.SignedReports.AsNoTracking().Where(x => x.RepId == repId && !x.IsDeleted && monthKeys.Contains(x.Year * 100 + x.Month)).ToListAsync(ct);
        foreach (var sr in signed)
            docs.Add(new ContributionDoc(sr.Kind == SignedReportKind.MonthlySales ? $"Báo cáo bán hàng tháng {sr.Month:00}/{sr.Year} (bản có dấu)" : $"Danh sách khách hàng tháng {sr.Month:00}/{sr.Year} (bản có dấu)",
                $"Tải lên {clock.ToLocal(sr.UploadedAtUtc):dd/MM/yyyy}", s.IsRep ? null : $"/admin/cuoi-thang/mau-giay?handler=Scan&id={sr.Id}"));
        return new RepContribution(key, row, areas, returning, missing, docs, allClosed);
    }

    private static string SettlementText(SettlementStatus st) => st switch
    {
        SettlementStatus.Draft => "Đang lập",
        SettlementStatus.WaitingRep => "Chờ chuyên viên ký",
        SettlementStatus.Signed => "Đã ký, chờ duyệt",
        _ => "Đã duyệt",
    };

    /// <summary>Tháng đã chốt của chính chuyên viên (F, /field/thang), mới nhất trước.</summary>
    public async Task<IReadOnlyList<(int Year, int Month, RepMonthRow Row)>> RepClosedMonthsAsync(UserScope s, CancellationToken ct = default)
    {
        var list = new List<(int, int, RepMonthRow)>();
        foreach (var c in await db.MonthCloses.AsNoTracking().Where(c => c.Status == MonthCloseStatus.Closed && c.Snapshot != null).OrderByDescending(c => c.Year).ThenByDescending(c => c.Month).Take(24).ToListAsync(ct))
        {
            var snap = System.Text.Json.JsonSerializer.Deserialize<MonthSnapshot>(c.Snapshot!, MonthCloseService.Json)!;
            if (snap.Reps.FirstOrDefault(r => r.RepId == s.UserId && (r.Visits > 0 || r.Quantity > 0 || r.SettlementId != null)) is { } row) list.Add((c.Year, c.Month, row with { Grade = null }));
        }
        return list;
    }
}
