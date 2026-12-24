using System.Globalization;
using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public enum ReportGroupBy { Distributor, Rep, Product, SalesArea, Province, Day, Week, Month }

[Flags]
public enum ReportColumns { None = 0, CompanyShipped = 1, DistributorSold = 2, RepReceived = 4, RepSold = 8, Stock = 16, Revenue = 32, Visits = 64, SpreadOutlets = 128 }

public record CustomReportRequest(DateOnly From, DateOnly To, ReportGroupBy GroupBy, ReportColumns Columns);

/// <summary>Một dòng. Giá trị null = cột không áp dụng cho cách xem này, giao diện và Excel ghi "—" (không phải 0).</summary>
public record CustomReportRow(string Key, string Label, IReadOnlyDictionary<ReportColumns, decimal?> Values);

public record CustomReportResult(CustomReportRequest Request, IReadOnlyList<ReportColumns> Columns, IReadOnlyList<CustomReportRow> Rows, CustomReportRow Total, int ExcludedPartialReports);

/// <summary>Định nghĩa mẫu lưu jsonb: nút nhanh (khoảng ngày tương đối) hoặc khoảng ngày cố định, cách xem, cột.</summary>
public record SavedReportDefinition(QuickRange? Quick, DateOnly? From, DateOnly? To, ReportGroupBy GroupBy, ReportColumns Columns);

/// <summary>
/// A37 Báo cáo tùy chọn (BR-192): từ ngày nào đến ngày nào, nhóm theo một chiều, chọn cột, xem trước và xuất Excel, lưu mẫu.
/// Số cộng từ <see cref="ChainFacts"/> như Chuỗi hàng (BR-222); phạm vi theo người xem (BR-53).
/// </summary>
public class CustomReportService(AppDbContext db, ScopeService scope, ChainFacts facts, StockService stock, DistributorLedgerService ledger)
{
    public const string NoColumns = "Chọn ít nhất một cột.";
    public const string NeedName = "Đặt tên cho mẫu.";
    public const int MaxRangeDays = 3 * 366;
    public const string TooLong = "Khoảng ngày dài quá 3 năm, hãy chia nhỏ.";

    public static readonly ReportColumns[] AllColumns =
        [ReportColumns.CompanyShipped, ReportColumns.DistributorSold, ReportColumns.RepReceived, ReportColumns.RepSold, ReportColumns.Stock, ReportColumns.Revenue, ReportColumns.Visits, ReportColumns.SpreadOutlets];

    public static readonly ReportGroupBy[] AllGroups =
        [ReportGroupBy.Distributor, ReportGroupBy.Rep, ReportGroupBy.Product, ReportGroupBy.SalesArea, ReportGroupBy.Province, ReportGroupBy.Day, ReportGroupBy.Week, ReportGroupBy.Month];

    public static string? Validate(CustomReportRequest r) =>
        r.From > r.To ? DateRanges.StartAfterEnd
        : r.To.DayNumber - r.From.DayNumber > MaxRangeDays ? TooLong
        : (r.Columns & AllColumns.Aggregate(ReportColumns.None, (a, c) => a | c)) == ReportColumns.None ? NoColumns
        : null;

    private static bool IsTime(ReportGroupBy g) => g is ReportGroupBy.Day or ReportGroupBy.Week or ReportGroupBy.Month;

    /// <summary>Bảng áp dụng của kế hoạch M5 Task 19: cột nào có nghĩa với cách xem nào.</summary>
    public static bool Applies(ReportColumns c, ReportGroupBy g) => c switch
    {
        ReportColumns.CompanyShipped => g is ReportGroupBy.Distributor or ReportGroupBy.Product or ReportGroupBy.Province || IsTime(g),
        ReportColumns.DistributorSold => g is ReportGroupBy.Distributor or ReportGroupBy.Product or ReportGroupBy.Province,
        ReportColumns.RepReceived => g is not ReportGroupBy.SalesArea,
        ReportColumns.RepSold or ReportColumns.Revenue => g is not ReportGroupBy.Distributor,
        ReportColumns.Stock => g is ReportGroupBy.Distributor or ReportGroupBy.Rep or ReportGroupBy.Product,
        ReportColumns.Visits => g is ReportGroupBy.Rep or ReportGroupBy.SalesArea or ReportGroupBy.Province || IsTime(g),
        ReportColumns.SpreadOutlets => g is not ReportGroupBy.Distributor,
        _ => false,
    };

    public static string ColumnLabel(ReportColumns c) => c switch
    {
        ReportColumns.CompanyShipped => "Công ty xuất",
        ReportColumns.DistributorSold => "Nhà phân phối bán ra",
        ReportColumns.RepReceived => "Chuyên viên nhập",
        ReportColumns.RepSold => "Chuyên viên bán",
        ReportColumns.Stock => "Tồn",
        ReportColumns.Revenue => "Doanh thu (đồng)",
        ReportColumns.Visits => "Lượt ghé",
        ReportColumns.SpreadOutlets => "Điểm rải",
        _ => "",
    };

    public static string GroupLabel(ReportGroupBy g) => g switch
    {
        ReportGroupBy.Distributor => "Nhà phân phối",
        ReportGroupBy.Rep => "Chuyên viên",
        ReportGroupBy.Product => "Sản phẩm",
        ReportGroupBy.SalesArea => "Khu vực",
        ReportGroupBy.Province => "Tỉnh",
        ReportGroupBy.Day => "Ngày",
        ReportGroupBy.Week => "Tuần",
        _ => "Tháng",
    };

    public static string QuickLabel(QuickRange q) => q switch
    {
        QuickRange.ThisWeek => "Tuần này",
        QuickRange.ThisMonth => "Tháng này",
        QuickRange.ThisQuarter => "Quý này",
        QuickRange.ThisYear => "Năm nay",
        _ => "Cùng kỳ năm trước",
    };

    public async Task<(CustomReportResult? Result, string? Error)> RunAsync(UserScope s, CustomReportRequest r)
    {
        if (Validate(r) is { } error) return (null, error);
        var (from, to, g) = (r.From, r.To, r.GroupBy);
        var columns = AllColumns.Where(c => r.Columns.HasFlag(c)).ToList();
        var cells = new Dictionary<string, Dictionary<ReportColumns, decimal>>();
        void Add(string key, ReportColumns c, decimal v)
        {
            if (!cells.TryGetValue(key, out var row)) cells[key] = row = [];
            row[c] = row.GetValueOrDefault(c) + v;
        }
        bool Want(ReportColumns c) => columns.Contains(c) && Applies(c, g);
        var areas = g == ReportGroupBy.SalesArea ? await AreaOfCommuneAsync() : [];
        var totals = new Dictionary<ReportColumns, decimal>();
        var excluded = 0;

        if (Want(ReportColumns.CompanyShipped))
            foreach (var x in await facts.Shipments(s).Where(x => x.Date >= from && x.Date <= to).ToListAsync())
                Add(Key(g, x.DistributorId, null, x.ProductId, null, x.ProvinceId, x.Date), ReportColumns.CompanyShipped, x.Qty);

        if (Want(ReportColumns.DistributorSold))
        {
            var reports = await facts.ReportsTouchingAsync(s, from, to);
            foreach (var x in reports.Where(x => ChainFacts.Inside(x, from, to)))
                Add(Key(g, x.DistributorId, null, x.ProductId, null, x.ProvinceId, x.From), ReportColumns.DistributorSold, x.Qty);
            excluded = reports.Where(x => ChainFacts.Partial(x, from, to)).Select(x => x.ReportId).Distinct().Count();
        }

        if (Want(ReportColumns.RepReceived))
            foreach (var x in await facts.Receipts(s).Where(x => x.Date >= from && x.Date <= to).ToListAsync())
                Add(Key(g, x.DistributorId, x.RepId, x.ProductId, null, x.ProvinceId, x.Date), ReportColumns.RepReceived, x.Qty);

        if (Want(ReportColumns.RepSold) || Want(ReportColumns.Revenue) || Want(ReportColumns.SpreadOutlets))
        {
            var sales = await facts.Sales(s).Where(x => x.Date >= from && x.Date <= to).ToListAsync();
            foreach (var x in sales)
            {
                var key = Key(g, null, x.RepId, x.ProductId, areas.GetValueOrDefault(x.CommuneId), x.ProvinceId, x.Date);
                if (Want(ReportColumns.RepSold)) Add(key, ReportColumns.RepSold, x.Qty);
                if (Want(ReportColumns.Revenue)) Add(key, ReportColumns.Revenue, x.Amount);
            }
            // Điểm rải trên nhiều ngày = cộng theo ngày số điểm có đơn trong ngày đó (BR-154, khớp mẫu giấy)
            if (Want(ReportColumns.SpreadOutlets))
            {
                foreach (var grp in sales.Select(x => (Key: Key(g, null, x.RepId, x.ProductId, areas.GetValueOrDefault(x.CommuneId), x.ProvinceId, x.Date), x.Date, x.OutletId)).Distinct().GroupBy(x => x.Key))
                    Add(grp.Key, ReportColumns.SpreadOutlets, grp.Count());
                totals[ReportColumns.SpreadOutlets] = sales.Select(x => (x.Date, x.OutletId)).Distinct().Count();
            }
        }

        if (Want(ReportColumns.Visits))
        {
            var visits = await scope.ByRep(s, db.Visits).Where(v => !v.IsCancelled && v.Status == VisitStatus.Saved && v.BusinessDate >= from && v.BusinessDate <= to)
                .Select(v => new { v.RepId, v.Outlet.CommuneId, v.Outlet.Commune.ProvinceId, v.BusinessDate }).ToListAsync();
            foreach (var v in visits) Add(Key(g, null, v.RepId, null, areas.GetValueOrDefault(v.CommuneId), v.ProvinceId, v.BusinessDate), ReportColumns.Visits, 1);
        }

        if (Want(ReportColumns.Stock)) await AddStockAsync(s, g, to, Add);

        var labels = await LabelsAsync(g, cells.Keys, from, to);
        var rows = cells.Keys.Select(k => new CustomReportRow(k, labels.GetValueOrDefault(k, k),
                columns.ToDictionary(c => c, c => Applies(c, g) ? cells[k].GetValueOrDefault(c) : (decimal?)null)))
            .OrderBy(x => Order(g, x.Key, labels)).ThenBy(x => x.Label, StringComparer.Create(CultureInfo.GetCultureInfo("vi-VN"), true)).ToList();
        var total = new CustomReportRow("", "Cộng", columns.ToDictionary(c => c, c => Applies(c, g) ? totals.TryGetValue(c, out var t) ? t : rows.Sum(x => x.Values[c] ?? 0) : (decimal?)null));
        return (new CustomReportResult(r, columns, rows, total, excluded), null);
    }

    /// <summary>Tồn cuối ngày To: nhà phân phối theo sổ nhà phân phối (BR-190), chuyên viên và sản phẩm theo hàng trên tay (BR-21).</summary>
    private async Task AddStockAsync(UserScope s, ReportGroupBy g, DateOnly to, Action<string, ReportColumns, decimal> add)
    {
        if (g == ReportGroupBy.Distributor)
        {
            foreach (var (id, book) in (await ledger.AllAsync(s, to)).Where(x => x.Value.Total.Stock != 0))
                add(id.ToString(CultureInfo.InvariantCulture), ReportColumns.Stock, book.Total.Stock);
            return;
        }
        var reps = scope.Users(s).Select(u => u.Id);
        var held = await stock.Movements().Where(m => reps.Contains(m.RepId) && m.BusinessDate <= to)
            .GroupBy(m => new { m.RepId, m.ProductId }).Select(x => new { x.Key.RepId, x.Key.ProductId, Qty = x.Sum(m => m.Quantity) }).ToListAsync();
        foreach (var h in held.Where(h => h.Qty != 0))
            add(g == ReportGroupBy.Rep ? h.RepId.ToString() : h.ProductId.ToString(CultureInfo.InvariantCulture), ReportColumns.Stock, h.Qty);
    }

    private static string Key(ReportGroupBy g, int? distributorId, Guid? repId, int? productId, int? areaId, int provinceId, DateOnly date) => g switch
    {
        ReportGroupBy.Distributor => distributorId!.Value.ToString(CultureInfo.InvariantCulture),
        ReportGroupBy.Rep => repId!.Value.ToString(),
        ReportGroupBy.Product => productId!.Value.ToString(CultureInfo.InvariantCulture),
        ReportGroupBy.SalesArea => areaId?.ToString(CultureInfo.InvariantCulture) ?? "0",
        ReportGroupBy.Province => provinceId.ToString(CultureInfo.InvariantCulture),
        ReportGroupBy.Day => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        ReportGroupBy.Week => WeekMath.WeekStartOf(date).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        _ => date.ToString("yyyy-MM", CultureInfo.InvariantCulture),
    };

    /// <summary>Thời gian theo thứ tự lịch, sản phẩm theo thứ tự danh mục, còn lại theo tên. "Chưa vào khu vực" xuống cuối.</summary>
    private static string Order(ReportGroupBy g, string key, IReadOnlyDictionary<string, string> labels) =>
        IsTime(g) ? key : g == ReportGroupBy.Product ? labels.GetValueOrDefault("#" + key, "") : g == ReportGroupBy.SalesArea && key == "0" ? "~" : "";

    private async Task<Dictionary<int, int>> AreaOfCommuneAsync() =>
        (await db.SalesAreaCommunes.Where(x => x.SalesArea.IsActive).Select(x => new { x.CommuneId, x.SalesAreaId }).ToListAsync())
            .GroupBy(x => x.CommuneId).ToDictionary(x => x.Key, x => x.Min(y => y.SalesAreaId));

    private async Task<Dictionary<string, string>> LabelsAsync(ReportGroupBy g, IEnumerable<string> keys, DateOnly from, DateOnly to)
    {
        var list = keys.ToList();
        var ints = list.Select(k => int.TryParse(k, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : -1).Where(n => n > 0).ToList();
        switch (g)
        {
            case ReportGroupBy.Distributor:
                return await db.Distributors.Where(d => ints.Contains(d.Id)).ToDictionaryAsync(d => d.Id.ToString(CultureInfo.InvariantCulture), d => d.Name);
            case ReportGroupBy.Rep:
                var ids = list.Select(k => Guid.TryParse(k, out var id) ? id : Guid.Empty).ToList();
                return await db.Users.Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id.ToString(), u => u.FullName);
            case ReportGroupBy.Product:
                var products = await db.Products.Where(p => ints.Contains(p.Id)).Select(p => new { p.Id, p.Name, p.SortOrder }).ToListAsync();
                return products.SelectMany(p => new[]
                {
                    KeyValuePair.Create(p.Id.ToString(CultureInfo.InvariantCulture), p.Name),
                    KeyValuePair.Create("#" + p.Id.ToString(CultureInfo.InvariantCulture), p.SortOrder.ToString("D6", CultureInfo.InvariantCulture)),
                }).ToDictionary();
            case ReportGroupBy.SalesArea:
                var areas = await db.SalesAreas.Where(a => ints.Contains(a.Id)).ToDictionaryAsync(a => a.Id.ToString(CultureInfo.InvariantCulture), a => a.Name);
                areas["0"] = "Chưa vào khu vực";
                return areas;
            case ReportGroupBy.Province:
                return await db.Provinces.Where(p => ints.Contains(p.Id)).ToDictionaryAsync(p => p.Id.ToString(CultureInfo.InvariantCulture), p => p.Name);
            case ReportGroupBy.Day:
                return list.ToDictionary(k => k, k => DateOnly.ParseExact(k, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
            case ReportGroupBy.Week:
                // Tuần cắt theo khoảng ngày đang chọn ở hai đầu
                return list.ToDictionary(k => k, k =>
                {
                    var start = DateOnly.ParseExact(k, "yyyy-MM-dd", CultureInfo.InvariantCulture);
                    var (a, b) = (start < from ? from : start, start.AddDays(6) > to ? to : start.AddDays(6));
                    return $"Tuần {a:dd/MM} – {b:dd/MM/yyyy}";
                });
            default:
                return list.ToDictionary(k => k, k => "Tháng " + DateOnly.ParseExact(k + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("MM/yyyy", CultureInfo.InvariantCulture));
        }
    }

    // ----- Mẫu đã lưu: của riêng từng người -----

    public Task<List<SavedReport>> ListTemplatesAsync(UserScope s) =>
        db.SavedReports.AsNoTracking().Where(x => x.OwnerId == s.UserId).OrderBy(x => x.Name).ToListAsync();

    public async Task<SavedReport?> FindTemplateAsync(UserScope s, int id) =>
        await db.SavedReports.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.OwnerId == s.UserId);

    /// <summary>Lưu mẫu; trùng tên với mẫu của chính mình thì ghi đè.</summary>
    public async Task<string?> SaveTemplateAsync(UserScope s, string? name, SavedReportDefinition d)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name)) return NeedName;
        if (name.Length > 100) name = name[..100];
        var existing = await db.SavedReports.SingleOrDefaultAsync(x => x.OwnerId == s.UserId && x.Name == name);
        if (existing is null) db.SavedReports.Add(existing = new SavedReport { OwnerId = s.UserId, Name = name });
        existing.Definition = JsonSerializer.Serialize(d, Json);
        await db.SaveChangesAsync();
        return null;
    }

    public static SavedReportDefinition? ReadDefinition(SavedReport r)
    {
        try { return JsonSerializer.Deserialize<SavedReportDefinition>(r.Definition, Json); }
        catch (JsonException) { return null; }
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } };
}
