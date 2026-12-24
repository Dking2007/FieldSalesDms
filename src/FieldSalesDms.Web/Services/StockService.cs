using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FieldSalesDms.Web.Services;

public sealed record ReceiptLineInput(int ProductId, int Quantity);

/// <summary>Một phiếu nhận để hiện trong danh sách: Hàng trên tay, Duyệt phiếu nhận, bảng tin Luồng hàng.</summary>
public sealed record ReceiptSummary(int Id, Guid RepId, string RepName, string BranchName, string DistributorName, string WarehouseName, DateTime ReceivedAtUtc, string? DocumentNo, string? Note,
    IReadOnlyList<(string Product, int Qty)> Lines, ReceiptCheckStatus Status, string? CheckNote, Guid PhotoId)
{
    public int Total => Lines.Sum(l => l.Qty);
    public string LinesText => string.Join(", ", Lines.Select(l => $"{l.Product} {l.Qty:N0}"));
}

public sealed record AdjustmentLineInput(int ProductId, int Quantity);

/// <summary>Phiếu điều chỉnh: số dương là thêm, âm là bớt. MonthlySettlementId có khi lập từ đối chiếu tháng (M7, BR-73).</summary>
public sealed record NewAdjustment(Guid ClientId, Guid RepId, AdjustmentReason Reason, string Note, IReadOnlyList<AdjustmentLineInput> Lines, int? MonthlySettlementId = null);

public sealed record AdjustmentSummary(int Id, Guid RepId, string RepName, string BranchName, DateTime AdjustedAtUtc, AdjustmentReason Reason, string Note, string CreatedByName,
    IReadOnlyList<(string Product, int Qty)> Lines)
{
    public int Total => Lines.Sum(l => l.Qty);
}

/// <summary>Một sản phẩm trong phiếu điều chỉnh: chuyên viên đang giữ bao nhiêu.</summary>
public sealed record HeldProduct(int ProductId, string Name, int OnHand);

/// <summary>
/// Một dòng Luồng hàng: chuyên viên × sản phẩm trong kỳ [from, to] (BR-21). Current = Opening + Received − Sold + Adjusted,
/// bằng hàng trên tay khi kỳ kết thúc hôm nay. AvgDaily28 là bán bình quân một ngày làm việc trong 28 ngày tới hôm qua.
/// </summary>
public sealed record FlowRow(Guid RepId, string RepName, int? BranchId, string BranchName, int ProductId, string ProductName, int Opening, int Received, int Sold, int Adjusted, int Current,
    decimal AvgDaily28, int? DaysCover, StockLevel Level);

/// <summary>
/// Phiếu nhận chuyên viên gửi lên. Không có RepId: luôn là người đang đăng nhập (BR-53). Có GPS thì ghi điểm vị trí (BR-120); DeviceId để kiểm giờ máy (BR-202).
/// CreatedAtDevice: giờ lập trên máy khi phiếu gửi từ hàng đợi (BR-185), dùng làm giờ nhận nếu không sau lúc này, còn trong cửa sổ nhập bù và ngày chưa chốt.
/// </summary>
public sealed record NewReceipt(Guid ClientId, int DistributorId, int WarehouseId, Guid PhotoId, string? DocumentNo, string? Note, IReadOnlyList<ReceiptLineInput> Lines,
    double? Latitude = null, double? Longitude = null, double? AccuracyMeters = null, string? DeviceId = null, DateTime? CreatedAtDevice = null);

/// <summary>
/// Hàng trên tay của chuyên viên, luôn tính từ chứng từ (BR-21), và phiếu nhận hàng (BR-22).
/// Chứng từ làm đổi tồn của một chuyên viên lưu lần lượt qua RepLock (BR-200).
/// </summary>
public class StockService(AppDbContext db, ScopeService scope, PhotoService photos, SettingService settings, IRestockScheduleSource schedule, IAuditContext audit, IClock clock,
    LocationPingService pings, ReadCache cache)
{
    public const int MaxLineQuantity = 100_000;
    public const string NoPhoto = "Chưa chụp ảnh phiếu xuất của nhà phân phối.";
    public const string PhotoUsed = "Ảnh này đã dùng cho phiếu khác, hãy chụp lại.";
    public const string NoLines = "Chưa chọn sản phẩm nào.";
    public const string InactiveDistributor = "Nhà phân phối này đang không hoạt động.";
    public const string NoWarehouse = "Chọn kho lấy hàng của nhà phân phối này.";
    public const string CannotReview = "Chỉ Bộ phận tổng hợp hoặc Trưởng phòng được kiểm tra phiếu.";
    public const string AlreadyReviewed = "Phiếu này đã được kiểm tra.";
    public const string NeedSupplementNote = "Ghi rõ cần bổ sung gì cho chuyên viên.";
    public const string CannotAdjust = "Chỉ Bộ phận tổng hợp hoặc Trưởng phòng được lập phiếu điều chỉnh.";
    public const string NeedAdjustNote = "Ghi lý do điều chỉnh.";
    public const string NoAdjustLines = "Chưa nhập số bao cần thêm hoặc bớt.";

    /// <summary>Mọi dòng chuyển động từ chứng từ chưa xóa: nhận, điều chỉnh, bán (phiếu đơn chưa hủy, đã vào sổ).</summary>
    internal IQueryable<StockMovement> Movements() => ReceiptMovements().Concat(AdjustmentMovements()).Concat(SaleMovements());

    /// <summary>Phiếu đơn bị hủy hoặc đang "cần sửa" (NeedsFix) không trừ tồn (BR-21, BR-185, BR-202). Mốc thời gian là giờ lập trên máy.</summary>
    private IQueryable<StockMovement> SaleMovements() =>
        from l in db.VisitLines
        where !l.Visit.IsCancelled && l.Visit.Status == VisitStatus.Saved
        select new StockMovement
        {
            RepId = l.Visit.RepId, ProductId = l.ProductId, AtUtc = l.Visit.VisitedAtUtc, BusinessDate = l.Visit.BusinessDate,
            Quantity = -l.Quantity, Kind = StockMovementKind.Sale,
        };

    private IQueryable<StockMovement> ReceiptMovements() =>
        from l in db.StockReceiptLines
        where !l.StockReceipt.IsDeleted
        select new StockMovement
        {
            RepId = l.StockReceipt.RepId, ProductId = l.ProductId, AtUtc = l.StockReceipt.ReceivedAtUtc, BusinessDate = l.StockReceipt.BusinessDate,
            Quantity = l.Quantity, Kind = StockMovementKind.Receipt,
        };

    private IQueryable<StockMovement> AdjustmentMovements() =>
        from l in db.StockAdjustmentLines
        where !l.StockAdjustment.IsDeleted
        select new StockMovement
        {
            RepId = l.StockAdjustment.RepId, ProductId = l.ProductId, AtUtc = l.StockAdjustment.AdjustedAtUtc, BusinessDate = l.StockAdjustment.BusinessDate,
            Quantity = l.Quantity, Kind = StockMovementKind.Adjustment,
        };

    /// <summary>Số bao trên tay theo sản phẩm (BR-21), bỏ sản phẩm bằng 0. atUtc có giá trị thì chỉ tính chứng từ đến đúng mốc đó (gồm cả mốc).</summary>
    public async Task<IReadOnlyDictionary<int, int>> GetOnHandAsync(Guid repId, DateTime? atUtc = null)
    {
        var q = Movements().Where(m => m.RepId == repId);
        if (atUtc is { } at) q = q.Where(m => m.AtUtc <= at);
        var rows = await q.GroupBy(m => m.ProductId).Select(g => new { g.Key, Qty = g.Sum(m => m.Quantity) }).ToListAsync();
        return rows.Where(r => r.Qty != 0).ToDictionary(r => r.Key, r => r.Qty);
    }

    /// <summary>
    /// Tồn sổ sách theo ngày nghiệp vụ (BR-21): cộng mọi chứng từ có ngày nghiệp vụ trước beforeDate, bỏ sản phẩm bằng 0.
    /// Dùng cho số đầu kỳ, cuối kỳ của tháng (beforeDate = ngày đầu tháng sau): phiếu nhập bù lùi ngày vẫn vào đúng tháng.
    /// </summary>
    public async Task<IReadOnlyDictionary<int, int>> GetBookBalanceAsync(Guid repId, DateOnly beforeDate, CancellationToken ct = default)
    {
        var rows = await Movements().Where(m => m.RepId == repId && m.BusinessDate < beforeDate)
            .GroupBy(m => m.ProductId).Select(g => new { g.Key, Qty = g.Sum(m => m.Quantity) }).ToListAsync(ct);
        return rows.Where(r => r.Qty != 0).ToDictionary(r => r.Key, r => r.Qty);
    }

    public async Task<int> GetOnHandAsync(Guid repId, int productId, DateTime? atUtc = null)
    {
        var q = Movements().Where(m => m.RepId == repId && m.ProductId == productId);
        if (atUtc is { } at) q = q.Where(m => m.AtUtc <= at);
        return await q.SumAsync(m => m.Quantity);
    }

    /// <summary>
    /// Bán bình quân một ngày theo sản phẩm: tổng bán trong [asOf − days, asOf − 1] chia số ngày làm việc trong khoảng đó (BR-27, BR-211).
    /// Chưa có phiếu đơn (M2) nên luôn rỗng; M4 nối SaleMovements() là tự có số.
    /// </summary>
    public async Task<IReadOnlyDictionary<int, decimal>> AverageDailySalesAsync(Guid repId, int days, DateOnly asOf)
    {
        var (from, to) = (asOf.AddDays(-days), asOf.AddDays(-1));
        var workingDays = WorkCalendar.WorkingDaysBetween(from.AddDays(-1), to);
        if (workingDays == 0) return new Dictionary<int, decimal>();
        var sold = await Movements().Where(m => m.RepId == repId && m.Kind == StockMovementKind.Sale && m.BusinessDate >= from && m.BusinessDate <= to)
            .GroupBy(m => m.ProductId).Select(g => new { g.Key, Qty = -g.Sum(m => m.Quantity) }).ToListAsync();
        return sold.Where(x => x.Qty > 0).ToDictionary(x => x.Key, x => (decimal)x.Qty / workingDays);
    }

    public async Task<decimal> AverageDailySalesAsync(Guid repId, int productId, int days, DateOnly asOf) =>
        (await AverageDailySalesAsync(repId, days, asOf)).GetValueOrDefault(productId);

    /// <summary>Số ngày làm việc tới lần nhận hàng sau. Kế hoạch tuần chưa có ngày Nhận hàng thì tạm tính một tuần làm việc.</summary>
    public static (RestockBasis Basis, int Days) ResolveDaysToNext(DateOnly? nextRestock, DateOnly today) =>
        nextRestock is { } next ? (RestockBasis.WeeklyPlan, Math.Max(1, WorkCalendar.WorkingDaysBetween(today, next))) : (RestockBasis.DefaultWeek, RestockAdvisor.DefaultDays);

    /// <summary>"Nên nhập thêm" từng sản phẩm còn nhận được (BR-211), bán bình quân 30 ngày của chính chuyên viên.</summary>
    public async Task<RestockPlan> SuggestRestockAsync(Guid repId)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        var next = await schedule.NextRestockDateAsync(repId, today);
        var (basis, days) = ResolveDaysToNext(next, today);
        var avg = await AverageDailySalesAsync(repId, 30, today);
        if (avg.Count == 0) return new(RestockBasis.NoSalesData, next, days, new Dictionary<int, int>());

        var ids = avg.Keys.ToList();
        var receivable = await db.Products.Where(p => ids.Contains(p.Id) && (p.Status == ProductStatus.New || p.Status == ProductStatus.Regular)).Select(p => p.Id).ToListAsync();
        var onHand = await GetOnHandAsync(repId);
        var qty = receivable.Select(id => (id, Qty: RestockAdvisor.Suggest(avg[id], days, onHand.GetValueOrDefault(id)))).Where(x => x.Qty > 0).ToDictionary(x => x.id, x => x.Qty);
        return new(basis, next, days, qty);
    }

    /// <summary>Màn Hàng trên tay: sản phẩm đang có hoặc có bán trong 28 ngày, kèm cảnh báo tồn (BR-27) và số nên nhập thêm (BR-211).</summary>
    public async Task<IReadOnlyList<StockStatusRow>> GetStockStatusAsync(Guid repId)
    {
        var today = clock.BusinessDate(clock.UtcNow);
        var onHand = await GetOnHandAsync(repId);
        var avg = await AverageDailySalesAsync(repId, 28, today);
        var plan = await SuggestRestockAsync(repId);
        var (low, over) = (await settings.GetIntAsync("LowStockDays", 5), await settings.GetIntAsync("OverStockDays", 45));
        var ids = onHand.Keys.Union(avg.Keys).ToList();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).OrderBy(p => p.SortOrder).ThenBy(p => p.Name).Select(p => new { p.Id, p.Name }).ToListAsync();
        return products.Select(p =>
        {
            var (qty, a) = (onHand.GetValueOrDefault(p.Id), avg.GetValueOrDefault(p.Id));
            return new StockStatusRow(p.Id, p.Name, qty, a, a > 0 ? (int)Math.Floor(Math.Max(0, qty) / a) : null, StockAlerts.Classify(qty, a, low, over), plan.QtyByProduct.GetValueOrDefault(p.Id));
        }).ToList();
    }

    /// <summary>
    /// Luồng hàng trong kỳ theo chuyên viên × sản phẩm, trong phạm vi người xem (BR-21, BR-51). Một câu truy vấn nhóm trên Movements(), không lặp từng người.
    /// Cột Bán bằng 0 tới khi có phiếu đơn (M4).
    /// </summary>
    public Task<IReadOnlyList<FlowRow>> GetFlowAsync(UserScope s, DateOnly from, DateOnly to, int? branchId = null) =>
        cache.GetAsync(s, $"flow|{from:yyyyMMdd}|{to:yyyyMMdd}|{clock.BusinessDate(clock.UtcNow):yyyyMMdd}|{branchId}", () => LoadFlowAsync(s, from, to, branchId));

    private async Task<IReadOnlyList<FlowRow>> LoadFlowAsync(UserScope s, DateOnly from, DateOnly to, int? branchId)
    {
        var users = scope.Users(s);
        if (branchId is { } b) users = users.Where(u => u.BranchId == b);
        var repIds = users.Select(u => u.Id);
        var sums = await Movements().Where(m => repIds.Contains(m.RepId) && m.BusinessDate <= to)
            .GroupBy(m => new { m.RepId, m.ProductId })
            .Select(g => new
            {
                g.Key.RepId, g.Key.ProductId,
                Opening = g.Sum(m => m.BusinessDate < from ? m.Quantity : 0),
                Received = g.Sum(m => m.BusinessDate >= from && m.Kind == StockMovementKind.Receipt ? m.Quantity : 0),
                Sold = g.Sum(m => m.BusinessDate >= from && m.Kind == StockMovementKind.Sale ? -m.Quantity : 0),
                Adjusted = g.Sum(m => m.BusinessDate >= from && m.Kind == StockMovementKind.Adjustment ? m.Quantity : 0),
            }).ToListAsync();
        sums = sums.Where(x => x.Opening != 0 || x.Received != 0 || x.Sold != 0 || x.Adjusted != 0).ToList();
        if (sums.Count == 0) return [];

        var ids = sums.Select(x => x.RepId).Distinct().ToList();
        var pids = sums.Select(x => x.ProductId).Distinct().ToList();
        var reps = await db.Users.AsNoTracking().Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, u.FullName, u.BranchId, Branch = u.Branch != null ? u.Branch.Name : "" }).ToDictionaryAsync(u => u.Id);
        var products = await db.Products.AsNoTracking().Where(p => pids.Contains(p.Id)).Select(p => new { p.Id, p.Name, p.SortOrder }).ToDictionaryAsync(p => p.Id);
        var avg = await AverageDailySalesByRepAsync(ids, 28, clock.BusinessDate(clock.UtcNow));
        var (low, over) = (await settings.GetIntAsync("LowStockDays", 5), await settings.GetIntAsync("OverStockDays", 45));

        return sums.Select(x =>
        {
            var (rep, product, a) = (reps[x.RepId], products[x.ProductId], avg.GetValueOrDefault((x.RepId, x.ProductId)));
            var current = x.Opening + x.Received - x.Sold + x.Adjusted;
            return (Sort: product.SortOrder, Row: new FlowRow(x.RepId, rep.FullName, rep.BranchId, rep.Branch, x.ProductId, product.Name, x.Opening, x.Received, x.Sold, x.Adjusted, current,
                a, a > 0 ? (int)Math.Floor(Math.Max(0, current) / a) : null, StockAlerts.Classify(current, a, low, over)));
        }).OrderBy(x => x.Row.BranchName).ThenBy(x => x.Row.RepName).ThenBy(x => x.Row.RepId).ThenBy(x => x.Sort).ThenBy(x => x.Row.ProductName).Select(x => x.Row).ToList();
    }

    /// <summary>Bán bình quân một ngày làm việc của nhiều chuyên viên cùng lúc, như AverageDailySalesAsync.</summary>
    private async Task<Dictionary<(Guid RepId, int ProductId), decimal>> AverageDailySalesByRepAsync(IReadOnlyCollection<Guid> repIds, int days, DateOnly asOf)
    {
        var (from, to) = (asOf.AddDays(-days), asOf.AddDays(-1));
        var workingDays = WorkCalendar.WorkingDaysBetween(from.AddDays(-1), to);
        if (workingDays == 0) return [];
        var sold = await Movements().Where(m => repIds.Contains(m.RepId) && m.Kind == StockMovementKind.Sale && m.BusinessDate >= from && m.BusinessDate <= to)
            .GroupBy(m => new { m.RepId, m.ProductId }).Select(g => new { g.Key.RepId, g.Key.ProductId, Qty = -g.Sum(m => m.Quantity) }).ToListAsync();
        return sold.Where(x => x.Qty > 0).ToDictionary(x => (x.RepId, x.ProductId), x => (decimal)x.Qty / workingDays);
    }

    /// <summary>Bảng tin phiếu nhận mới (BR-23): trong phạm vi, mã lớn hơn afterId, mới nhất trước.</summary>
    public Task<List<ReceiptSummary>> ReceiptFeedAsync(UserScope s, int? afterId, int take = 20, int? branchId = null)
    {
        var q = scope.ByRep(s, db.StockReceipts).Where(r => !r.IsDeleted && r.Id > (afterId ?? 0));
        if (branchId is { } b) q = q.Where(r => r.Rep.BranchId == b);
        return SummariesAsync(q.OrderByDescending(r => r.Id).Take(take));
    }

    /// <summary>Lập phiếu nhận hàng (BR-22). Gửi lại cùng ClientId thì trả phiếu đã có (BR-199).</summary>
    public async Task<ServiceResult<StockReceipt>> CreateReceiptAsync(UserScope s, NewReceipt input)
    {
        if (!s.IsRep) throw new ForbiddenException("Chỉ chuyên viên bán hàng lập phiếu nhận hàng.");
        var clientId = input.ClientId == Guid.Empty ? Guid.NewGuid() : input.ClientId;

        await using var tx = await db.Database.BeginTransactionAsync();
        await RepLock.AcquireAsync(db, s.UserId);
        if (await FindReceiptAsync(s.UserId, clientId) is { } existing) return ServiceResult<StockReceipt>.Success(existing);

        var errors = new Dictionary<string, string>();
        if (!await scope.Distributors(s).AnyAsync(d => d.Id == input.DistributorId && d.Status == DistributorStatus.Active))
            errors["DistributorId"] = InactiveDistributor;
        else if (!await db.DistributorWarehouses.AnyAsync(w => w.Id == input.WarehouseId && w.DistributorId == input.DistributorId && w.IsActive))
            errors["WarehouseId"] = NoWarehouse;

        if (await CheckReceiptPhotoAsync(s, input.PhotoId) is { } photoError) errors["PhotoId"] = photoError;

        var lines = input.Lines.Where(l => l.Quantity > 0).GroupBy(l => l.ProductId).Select(g => (ProductId: g.Key, Quantity: g.Sum(l => (long)l.Quantity))).ToList();
        if (lines.Count == 0) errors["Lines"] = NoLines;
        else if (lines.Any(l => l.Quantity > MaxLineQuantity)) errors["Lines"] = "Mỗi sản phẩm nhận tối đa 100.000 bao.";
        else
        {
            var ids = lines.Select(l => l.ProductId).ToList();
            var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
            if (products.Count != ids.Count) errors["Lines"] = "Có sản phẩm không còn trong danh mục, mở lại phiếu.";
            else if (products.Values.FirstOrDefault(p => p.Status is not (ProductStatus.New or ProductStatus.Regular)) is { } stopped)
                errors["Lines"] = stopped.Status == ProductStatus.Draft ? $"{stopped.Name} chưa mở bán." : $"{stopped.Name} đã ngừng nhận hàng.";
        }
        if (errors.Count > 0) return ServiceResult<StockReceipt>.Fail(errors);

        var now = await ReceivedAtAsync(s.UserId, input.CreatedAtDevice);
        var receipt = new StockReceipt
        {
            ClientId = clientId, RepId = s.UserId, DistributorId = input.DistributorId, DistributorWarehouseId = input.WarehouseId,
            DocumentPhotoId = input.PhotoId, DocumentNo = Clean(input.DocumentNo, 40), Note = Clean(input.Note, 500),
            ReceivedAtUtc = now, BusinessDate = clock.BusinessDate(now), CheckStatus = ReceiptCheckStatus.Pending, DeviceId = Clean(input.DeviceId, 64),
        };
        foreach (var l in lines) receipt.Lines.Add(new StockReceiptLine { ProductId = l.ProductId, Quantity = (int)l.Quantity });
        db.StockReceipts.Add(receipt);
        try
        {
            await db.SaveChangesAsync();
            if (input.Latitude is { } lat && input.Longitude is { } lng)
                await pings.RecordAsync(s.UserId, LocationSource.Receipt, lat, lng, input.AccuracyMeters, now, receipt.Id);
            await tx.CommitAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Hai lượt gửi cùng ClientId lọt qua khóa: trả phiếu đã lưu
            await tx.RollbackAsync();
            db.ChangeTracker.Clear();
            if (await FindReceiptAsync(s.UserId, clientId) is { } saved) return ServiceResult<StockReceipt>.Success(saved);
            throw;
        }
        return ServiceResult<StockReceipt>.Success(receipt);
    }

    /// <summary>
    /// Giờ nhận của phiếu: giờ lập trên máy nếu phiếu gửi muộn từ hàng đợi (BR-185), để phiếu đơn lập sau đó trong ngày thấy đủ tồn.
    /// Giờ máy sau lúc này, quá cửa sổ nhập bù (BackfillMaxDays) hoặc rơi vào ngày đã chốt thì lấy giờ máy chủ nhận, không đổi số đã chốt.
    /// </summary>
    private async Task<DateTime> ReceivedAtAsync(Guid repId, DateTime? createdAtDevice)
    {
        var now = clock.UtcNow;
        if (createdAtDevice is not { } raw) return now;
        var at = raw.Kind switch { DateTimeKind.Utc => raw, DateTimeKind.Local => raw.ToUniversalTime(), _ => DateTime.SpecifyKind(raw, DateTimeKind.Utc) };
        var date = clock.BusinessDate(at);
        if (at > now || date < clock.BusinessDate(now).AddDays(-await settings.GetIntAsync("BackfillMaxDays", 2))) return now;
        return await db.DayCloses.AnyAsync(d => d.RepId == repId && d.BusinessDate == date) ? now : at;
    }

    public const string NeedCancelReason = "Cần ghi lý do hủy.";
    public const string ReceiptNotFound = "Không tìm thấy phiếu nhận này.";

    public static string ReceiptSoldError(string name, string unit, int held) =>
        $"Hàng của phiếu này đã bán, không hủy được. Chỉ còn {Math.Max(0, held):N0} {unit} {name}.";

    /// <summary>
    /// Chuyên viên hủy phiếu nhận của mình trước khi chốt ngày (BR-28, BR-56): xóa mềm kèm lý do, có nhật ký (BR-60).
    /// Không cho hủy nếu hàng của phiếu đã bán làm tồn âm.
    /// </summary>
    public async Task<ServiceResult<StockReceipt>> CancelReceiptAsync(UserScope s, int receiptId, string? reason)
    {
        if (!s.IsRep) throw new ForbiddenException("Chỉ chuyên viên bán hàng hủy phiếu nhận của mình.");
        reason = Clean(reason, 500);
        if (reason is null) return ServiceResult<StockReceipt>.Fail("Reason", NeedCancelReason);
        await using var tx = await db.Database.BeginTransactionAsync();
        await RepLock.AcquireAsync(db, s.UserId);
        var receipt = await OwnOpenReceiptAsync(s, receiptId);
        if (receipt is null) return ServiceResult<StockReceipt>.Fail(ReceiptNotFound);
        if (await db.DayCloses.AnyAsync(d => d.RepId == s.UserId && d.BusinessDate == receipt.BusinessDate)) return ServiceResult<StockReceipt>.Fail(DayCloseService.ClosedMessage(receipt.BusinessDate));
        if (await CheckReceiptChangeAsync(s.UserId, receipt, new Dictionary<int, int>()) is { } sold) return ServiceResult<StockReceipt>.Fail("Lines", sold);

        (receipt.IsDeleted, receipt.DeletedAtUtc, receipt.DeletedById) = (true, clock.UtcNow, s.UserId);
        audit.Reason = reason;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult<StockReceipt>.Success(receipt);
    }

    /// <summary>Chuyên viên sửa số bao phiếu nhận của mình trước khi chốt ngày (BR-28, BR-56). Không cho giảm nếu làm tồn âm.</summary>
    public async Task<ServiceResult<StockReceipt>> UpdateReceiptAsync(UserScope s, int receiptId, IReadOnlyList<ReceiptLineInput> lines, string? reason = null)
    {
        if (!s.IsRep) throw new ForbiddenException("Chỉ chuyên viên bán hàng sửa phiếu nhận của mình.");
        await using var tx = await db.Database.BeginTransactionAsync();
        await RepLock.AcquireAsync(db, s.UserId);
        var receipt = await OwnOpenReceiptAsync(s, receiptId);
        if (receipt is null) return ServiceResult<StockReceipt>.Fail(ReceiptNotFound);
        if (await db.DayCloses.AnyAsync(d => d.RepId == s.UserId && d.BusinessDate == receipt.BusinessDate)) return ServiceResult<StockReceipt>.Fail(DayCloseService.ClosedMessage(receipt.BusinessDate));
        var wanted = lines.Where(l => l.Quantity > 0).GroupBy(l => l.ProductId).ToDictionary(g => g.Key, g => g.Sum(l => l.Quantity));
        if (wanted.Count == 0) return ServiceResult<StockReceipt>.Fail("Lines", NoLines);
        if (wanted.Values.Any(q => q > MaxLineQuantity)) return ServiceResult<StockReceipt>.Fail("Lines", "Mỗi sản phẩm nhận tối đa 100.000 bao.");
        var ids = wanted.Keys.ToList();
        if (await db.Products.CountAsync(p => ids.Contains(p.Id) && p.Status != ProductStatus.Draft) != ids.Count) return ServiceResult<StockReceipt>.Fail("Lines", "Có sản phẩm không còn trong danh mục, mở lại phiếu.");
        if (await CheckReceiptChangeAsync(s.UserId, receipt, wanted) is { } sold) return ServiceResult<StockReceipt>.Fail("Lines", sold.Replace("không hủy được", "không giảm được"));

        foreach (var old in receipt.Lines.Where(l => !wanted.ContainsKey(l.ProductId)).ToList()) { receipt.Lines.Remove(old); db.StockReceiptLines.Remove(old); }
        foreach (var (pid, q) in wanted)
        {
            if (receipt.Lines.FirstOrDefault(l => l.ProductId == pid) is { } line) line.Quantity = q;
            else receipt.Lines.Add(new StockReceiptLine { ProductId = pid, Quantity = q });
        }
        audit.Reason = Clean(reason, 500);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult<StockReceipt>.Success(receipt);
    }

    private Task<StockReceipt?> OwnOpenReceiptAsync(UserScope s, int receiptId) =>
        scope.ByRep(s, db.StockReceipts).Include(r => r.Lines).FirstOrDefaultAsync(r => r.Id == receiptId && r.RepId == s.UserId && !r.IsDeleted);

    /// <summary>Đổi phiếu nhận thành số mới (rỗng = hủy) có làm tồn hiện tại âm không; trả câu báo theo sản phẩm đầu tiên bị âm.</summary>
    private async Task<string?> CheckReceiptChangeAsync(Guid repId, StockReceipt receipt, IReadOnlyDictionary<int, int> wanted)
    {
        var onHand = await GetOnHandAsync(repId);
        foreach (var l in receipt.Lines)
        {
            var after = onHand.GetValueOrDefault(l.ProductId) - l.Quantity + wanted.GetValueOrDefault(l.ProductId);
            if (after < 0)
            {
                var p = await db.Products.AsNoTracking().Where(x => x.Id == l.ProductId).Select(x => new { x.Name, x.Unit }).SingleAsync();
                return ReceiptSoldError(p.Name, p.Unit, onHand.GetValueOrDefault(l.ProductId));
            }
        }
        return null;
    }

    /// <summary>Phiếu nhận trong days ngày gần nhất của một chuyên viên, mới nhất trước (màn Hàng trên tay).</summary>
    public Task<List<ReceiptSummary>> RecentReceiptsForRepAsync(UserScope s, Guid repId, int days = 7)
    {
        var from = clock.BusinessDate(clock.UtcNow).AddDays(1 - days);
        return SummariesAsync(scope.ByRep(s, db.StockReceipts).Where(r => r.RepId == repId && !r.IsDeleted && r.BusinessDate >= from)
            .OrderByDescending(r => r.ReceivedAtUtc).ThenByDescending(r => r.Id));
    }

    /// <summary>Một phiếu nhận trong phạm vi người xem, null nếu không thấy.</summary>
    public async Task<ReceiptSummary?> ReceiptAsync(UserScope s, int id) =>
        (await SummariesAsync(scope.ByRep(s, db.StockReceipts).Where(r => r.Id == id && !r.IsDeleted))).FirstOrDefault();

    /// <summary>Phiếu nhận chờ kiểm tra trong phạm vi, cũ trước (BR-23, BR-24).</summary>
    public Task<List<ReceiptSummary>> PendingReceiptsAsync(UserScope s, int? branchId = null)
    {
        var q = scope.ByRep(s, db.StockReceipts).Where(r => !r.IsDeleted && r.CheckStatus == ReceiptCheckStatus.Pending);
        if (branchId is { } b) q = q.Where(r => r.Rep.BranchId == b);
        return SummariesAsync(q.OrderBy(r => r.ReceivedAtUtc).ThenBy(r => r.Id));
    }

    /// <summary>
    /// Kiểm tra phiếu nhận (BR-24): Đạt, hoặc Cần bổ sung kèm ghi chú cho chuyên viên. Chỉ người có quyền kiểm tra phiếu (BR-54, BR-213), chỉ phiếu đang chờ.
    /// Trả null khi lưu được, không thì câu báo lỗi.
    /// </summary>
    public async Task<string?> ReviewReceiptAsync(UserScope s, int receiptId, bool passed, string? note)
    {
        if (!s.Can(Perm.ReceiptsCheck)) return CannotReview;
        var r = await scope.ByRep(s, db.StockReceipts).FirstOrDefaultAsync(x => x.Id == receiptId && !x.IsDeleted);
        if (r is null) return "Không tìm thấy phiếu này.";
        if (r.CheckStatus != ReceiptCheckStatus.Pending) return AlreadyReviewed;
        note = Clean(note, 500);
        if (!passed && note is null) return NeedSupplementNote;

        (r.CheckStatus, r.CheckNote, r.CheckedById, r.CheckedAtUtc) = (passed ? ReceiptCheckStatus.Checked : ReceiptCheckStatus.NeedsSupplement, note, s.UserId, clock.UtcNow);
        audit.Reason = note;
        await db.SaveChangesAsync();
        return null;
    }

    /// <summary>
    /// Lập phiếu điều chỉnh hàng trên tay (BR-26): chỉ người có quyền điều chỉnh tồn (BR-54, BR-213), bắt buộc ghi lý do, không làm tồn âm.
    /// Lưu lần lượt theo chuyên viên (BR-200); gửi lại cùng ClientId thì trả phiếu đã có (BR-199).
    /// </summary>
    public async Task<ServiceResult<StockAdjustment>> CreateAdjustmentAsync(UserScope s, NewAdjustment input)
    {
        if (!s.Can(Perm.StockAdjust)) return ServiceResult<StockAdjustment>.Fail(CannotAdjust);
        if (!await scope.Reps(s).AnyAsync(u => u.Id == input.RepId)) return ServiceResult<StockAdjustment>.Fail("RepId", "Chọn chuyên viên cần điều chỉnh.");
        var clientId = input.ClientId == Guid.Empty ? Guid.NewGuid() : input.ClientId;

        var errors = new Dictionary<string, string>();
        var note = Clean(input.Note, 500);
        if (note is null) errors["Note"] = NeedAdjustNote;
        if (!Enum.IsDefined(input.Reason)) errors["Reason"] = "Chọn lý do điều chỉnh.";
        var lines = input.Lines.Where(l => l.Quantity != 0).GroupBy(l => l.ProductId).Select(g => (ProductId: g.Key, Quantity: g.Sum(l => (long)l.Quantity))).Where(l => l.Quantity != 0).ToList();
        if (lines.Count == 0) errors["Lines"] = NoAdjustLines;
        else if (lines.Any(l => Math.Abs(l.Quantity) > MaxLineQuantity)) errors["Lines"] = "Mỗi sản phẩm điều chỉnh tối đa 100.000 bao.";

        await using var tx = await db.Database.BeginTransactionAsync();
        await RepLock.AcquireAsync(db, input.RepId);
        if (await db.StockAdjustments.Include(a => a.Lines).FirstOrDefaultAsync(a => a.RepId == input.RepId && a.ClientId == clientId) is { } existing)
            return ServiceResult<StockAdjustment>.Success(existing);
        if (errors.Count > 0) return ServiceResult<StockAdjustment>.Fail(errors);

        var ids = lines.Select(l => l.ProductId).ToList();
        var names = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Name);
        if (names.Count != ids.Count) return ServiceResult<StockAdjustment>.Fail("Lines", "Có sản phẩm không còn trong danh mục, mở lại phiếu.");
        var onHand = await GetOnHandAsync(input.RepId);
        foreach (var l in lines.Where(l => l.Quantity < 0))
        {
            var held = onHand.GetValueOrDefault(l.ProductId);
            if (held + l.Quantity < 0) return ServiceResult<StockAdjustment>.Fail("Lines", $"Chỉ còn {held:N0} bao {names[l.ProductId]}, không bớt được {-l.Quantity:N0}.");
        }

        var now = clock.UtcNow;
        var adj = new StockAdjustment
        {
            ClientId = clientId, RepId = input.RepId, AdjustedAtUtc = now, BusinessDate = clock.BusinessDate(now), Reason = input.Reason, Note = note!,
            CreatedById = s.UserId, MonthlySettlementId = input.MonthlySettlementId,
        };
        foreach (var l in lines) adj.Lines.Add(new StockAdjustmentLine { ProductId = l.ProductId, Quantity = (int)l.Quantity });
        db.StockAdjustments.Add(adj);
        audit.Reason = note;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult<StockAdjustment>.Success(adj);
    }

    /// <summary>Phiếu điều chỉnh gần đây trong phạm vi, mới nhất trước.</summary>
    public async Task<List<AdjustmentSummary>> RecentAdjustmentsAsync(UserScope s, Guid? repId = null, int take = 30)
    {
        var q = scope.ByRep(s, db.StockAdjustments).Where(a => !a.IsDeleted);
        if (repId is { } r) q = q.Where(a => a.RepId == r);
        var rows = await q.OrderByDescending(a => a.AdjustedAtUtc).ThenByDescending(a => a.Id).Take(take).AsNoTracking().Select(a => new
        {
            a.Id, a.RepId, Rep = a.Rep.FullName, Branch = a.Rep.Branch != null ? a.Rep.Branch.Name : "", a.AdjustedAtUtc, a.Reason, a.Note,
            By = db.Users.Where(u => u.Id == a.CreatedById).Select(u => u.FullName).FirstOrDefault() ?? "",
            Lines = a.Lines.OrderBy(l => l.Product.SortOrder).ThenBy(l => l.Product.Name).Select(l => new { l.Product.Name, l.Quantity }).ToList(),
        }).ToListAsync();
        return rows.Select(a => new AdjustmentSummary(a.Id, a.RepId, a.Rep, a.Branch, a.AdjustedAtUtc, a.Reason, a.Note, a.By, a.Lines.Select(l => (l.Name, l.Quantity)).ToList())).ToList();
    }

    /// <summary>Sản phẩm hiện trong phiếu điều chỉnh của một chuyên viên: đang giữ, hoặc còn nhận hàng. Null nếu không thấy chuyên viên này.</summary>
    public async Task<List<HeldProduct>?> HeldProductsAsync(UserScope s, Guid repId)
    {
        if (!await scope.CanSeeRepAsync(s, repId)) return null;
        var onHand = await GetOnHandAsync(repId);
        var ids = onHand.Keys.ToList();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id) || p.Status == ProductStatus.New || p.Status == ProductStatus.Regular)
            .OrderBy(p => p.SortOrder).ThenBy(p => p.Name).Select(p => new { p.Id, p.Name }).ToListAsync();
        return products.Select(p => new HeldProduct(p.Id, p.Name, onHand.GetValueOrDefault(p.Id))).ToList();
    }

    private async Task<List<ReceiptSummary>> SummariesAsync(IQueryable<StockReceipt> q)
    {
        var rows = await q.AsNoTracking().Select(r => new
        {
            r.Id, r.RepId, Rep = r.Rep.FullName, Branch = r.Rep.Branch != null ? r.Rep.Branch.Name : "", Dist = r.Distributor.Name, Wh = r.DistributorWarehouse.Name,
            r.ReceivedAtUtc, r.DocumentNo, r.Note, r.CheckStatus, r.CheckNote, r.DocumentPhotoId,
            Lines = r.Lines.OrderBy(l => l.Product.SortOrder).ThenBy(l => l.Product.Name).Select(l => new { l.Product.Name, l.Quantity }).ToList(),
        }).ToListAsync();
        return rows.Select(r => new ReceiptSummary(r.Id, r.RepId, r.Rep, r.Branch, r.Dist, r.Wh, r.ReceivedAtUtc, r.DocumentNo, r.Note,
            r.Lines.Select(l => (l.Name, l.Quantity)).ToList(), r.CheckStatus, r.CheckNote, r.DocumentPhotoId)).ToList();
    }

    /// <summary>Ảnh phiếu xuất dùng được cho phiếu nhận mới không: của chính chuyên viên, đúng loại, chưa gắn phiếu nào (BR-22). Null là được.</summary>
    public async Task<string?> CheckReceiptPhotoAsync(UserScope s, Guid? photoId)
    {
        if (photoId is not { } id || !await db.Photos.AnyAsync(p => p.Id == id && p.RepId == s.UserId && p.Kind == PhotoKind.ReceiptDocument)) return NoPhoto;
        return await photos.IsAttachedAsync(id) ? PhotoUsed : null;
    }

    /// <summary>Sản phẩm còn nhận hàng (lifecycle §2: Mới, Đang bán), theo thứ tự danh mục.</summary>
    public Task<List<Product>> ReceivableProductsAsync() =>
        db.Products.AsNoTracking().Where(p => p.Status == ProductStatus.New || p.Status == ProductStatus.Regular).OrderBy(p => p.SortOrder).ThenBy(p => p.Name).ToListAsync();

    private Task<StockReceipt?> FindReceiptAsync(Guid repId, Guid clientId) =>
        db.StockReceipts.Include(r => r.Lines).FirstOrDefaultAsync(r => r.RepId == repId && r.ClientId == clientId);

    /// <summary>Nơi lấy hàng của phiếu nhận gần nhất chưa xóa, để chọn sẵn lần sau (BR-22, BR-98).</summary>
    public async Task<(int DistributorId, int WarehouseId)?> LastPlaceAsync(Guid repId)
    {
        var last = await db.StockReceipts.Where(r => r.RepId == repId && !r.IsDeleted).OrderByDescending(r => r.ReceivedAtUtc).ThenByDescending(r => r.Id)
            .Select(r => new { r.DistributorId, r.DistributorWarehouseId }).FirstOrDefaultAsync();
        return last is null ? null : (last.DistributorId, last.DistributorWarehouseId);
    }

    public async Task<int?> LastDistributorIdAsync(Guid repId) => (await LastPlaceAsync(repId))?.DistributorId;

    /// <summary>
    /// Chọn sẵn nơi lấy hàng (BR-194): có vị trí và có nơi trong bán kính thì nơi gần nhất; không thì nơi lần trước nếu còn trong danh sách; không thì để trống.
    /// Dùng cho cả nhà phân phối và kho.
    /// </summary>
    public static int? PickDefaultDistributor(IReadOnlyList<(int Id, double? Lat, double? Lng)> active, int? lastUsedId, double? lat, double? lng, int radiusMeters)
    {
        if (lat is { } la && lng is { } ln)
        {
            var near = active.Where(a => a.Lat is not null && a.Lng is not null)
                .Select(a => (a.Id, Distance: Geo.DistanceMeters(la, ln, a.Lat!.Value, a.Lng!.Value)))
                .Where(a => a.Distance <= radiusMeters).OrderBy(a => a.Distance).Select(a => (int?)a.Id).FirstOrDefault();
            if (near is not null) return near;
        }
        return lastUsedId is { } last && active.Any(a => a.Id == last) ? last : null;
    }

    /// <summary>Nhà phân phối chuyên viên được chọn khi nhận hàng: đang hoạt động, cùng phân hiệu (BR-187), kèm các kho đang dùng, xếp theo tên.</summary>
    public Task<List<Distributor>> ReceivableDistributorsAsync(UserScope s) =>
        scope.Distributors(s).Where(d => d.Status == DistributorStatus.Active && d.BranchId == s.BranchId)
            .Include(d => d.Warehouses.Where(w => w.IsActive).OrderBy(w => w.Name))
            .OrderBy(d => d.Name).AsNoTracking().ToListAsync();

    private static string? Clean(string? v, int max)
    {
        var t = v?.Trim();
        return string.IsNullOrEmpty(t) ? null : t.Length > max ? t[..max] : t;
    }
}
