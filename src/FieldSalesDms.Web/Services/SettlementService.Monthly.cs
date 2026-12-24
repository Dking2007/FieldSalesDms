using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Số của một sản phẩm trong đối chiếu tháng, tính từ chứng từ theo ngày nghiệp vụ (BR-73).</summary>
public sealed record SettlementLineValues(int ProductId, int Opening, int Received, int Sold, int Adjusted, int BookClosing, int Counted, int Difference, int Corrected)
{
    public int Remaining => Difference - Corrected;
}

/// <summary>Toàn bộ số của một bản đối chiếu tháng: các dòng, doanh thu, số phiếu đơn, số phiếu nhận, tồn đầu "tạm" hay không.</summary>
public sealed record SettlementFigures(IReadOnlyList<SettlementLineValues> Lines, decimal Revenue, int Visits, int Receipts, bool ProvisionalOpening);

/// <summary>Một dòng của bảng chuyên viên ở màn Kiểm kê & đối chiếu (A22).</summary>
public sealed record SettlementRow(Guid RepId, string RepName, int? BranchId, string BranchName, bool Counted, bool CountLate, int? SettlementId, SettlementStatus? Status,
    int DifferenceAbs, int RemainingAbs)
{
    /// <summary>Tình trạng hiện cho người dùng (không dùng mã nội bộ).</summary>
    public (string Text, string Css) Label => Status switch
    {
        null when !Counted => ("Chưa kiểm kê", "bad"),
        null => ("Đã kiểm kê", "info"),
        SettlementStatus.Draft when RemainingAbs > 0 => ("Có chênh lệch", "warn"),
        SettlementStatus.Draft => ("Chờ gửi ký", "info"),
        SettlementStatus.WaitingRep => ("Chờ chuyên viên ký", "warn"),
        SettlementStatus.Signed => ("Đã ký, chờ duyệt", "info"),
        _ => ("Đã duyệt", "ok"),
    };
}

/// <summary>
/// Đối chiếu tháng (BR-73): tính số, lập điều chỉnh theo kiểm kê (ghi ngày cuối tháng), yêu cầu giải trình, gửi chuyên viên ký, ký, duyệt.
/// Duyệt xong tính lại KPI để K12 có điểm (BR-115).
/// </summary>
public partial class SettlementService
{
    public const string CannotManage = "Bạn không có quyền đối chiếu tháng.";
    public const string SettlementNotFound = "Không tìm thấy bản đối chiếu tháng.";
    public const string UncorrectedDifference = "Còn chênh lệch chưa điều chỉnh.";
    public const string NeedExplanation = "Cần giải trình chênh lệch.";
    public const string ChangedAfterSend = "Số liệu thay đổi sau khi gửi ký";
    public const string NumbersChanged = "Số liệu vừa thay đổi do chứng từ được sửa, bản đối chiếu trở về nháp.";
    public const string NotDraft = "Bản đối chiếu không còn ở bước nháp.";
    public const string NotWaitingRep = "Bản đối chiếu này không chờ ký.";
    public const string NotSigned = "Chuyên viên chưa ký, chưa duyệt được.";
    public const string NothingToCorrect = "Không còn chênh lệch cần điều chỉnh.";
    public const string NeedSettlementSignature = "Cần ký tay trước khi xác nhận.";
    public const string AlreadyApproved = "Bản đối chiếu đã duyệt, không sửa được.";
    public const string ExplanationEmpty = "Ghi nội dung giải trình.";
    public const string RequestAlreadyOpen = "Đã có yêu cầu đang chờ chuyên viên.";

    private static string MonthKey(int y, int m) => $"{y:0000}-{m:00}";

    /// <summary>
    /// Số đối chiếu tháng của chuyên viên (BR-73). S = ngày 1 tháng, E = ngày 1 tháng sau, mọi chứng từ lấy theo ngày nghiệp vụ.
    /// Tồn đầu = tồn sổ sách trước S (gồm điều chỉnh đối chiếu tháng trước, đã ghi ngày cuối tháng trước). Điều chỉnh không gồm phiếu lập từ chính bản này (cột Corrected).
    /// Kiểm kê nộp sau cuối tháng: chênh lệch tính tại lúc kiểm (đếm − sổ lúc kiểm) rồi đặt vào tháng: Counted = BookClosing + chênh lệch.
    /// </summary>
    public async Task<SettlementFigures> ComputeAsync(Guid repId, int year, int month, int? settlementId, CancellationToken ct = default)
    {
        var start = new DateOnly(year, month, 1);
        var end = start.AddMonths(1);
        var opening = await stock.GetBookBalanceAsync(repId, start, ct);
        var moves = await stock.Movements().Where(m => m.RepId == repId && m.BusinessDate >= start && m.BusinessDate < end)
            .GroupBy(m => new { m.ProductId, m.Kind }).Select(g => new { g.Key.ProductId, g.Key.Kind, Qty = g.Sum(m => m.Quantity) }).ToListAsync(ct);
        var corrections = settlementId is { } sid
            ? await db.StockAdjustmentLines.Where(l => l.StockAdjustment.MonthlySettlementId == sid && !l.StockAdjustment.IsDeleted)
                .Select(l => new { l.ProductId, l.Quantity, InMonth = l.StockAdjustment.BusinessDate >= start && l.StockAdjustment.BusinessDate < end }).ToListAsync(ct)
            : [];
        var count = await db.StockCountLines.AsNoTracking().Where(l => l.StockCount.RepId == repId && l.StockCount.Year == year && l.StockCount.Month == month)
            .Select(l => new { l.ProductId, l.BookQuantity, l.CountedQuantity }).ToListAsync(ct);

        int Move(int p, StockMovementKind k) => moves.Where(x => x.ProductId == p && x.Kind == k).Sum(x => x.Qty);
        var products = opening.Keys.Union(moves.Select(x => x.ProductId)).Union(corrections.Select(x => x.ProductId)).Union(count.Select(x => x.ProductId)).Order();
        var lines = new List<SettlementLineValues>();
        foreach (var p in products)
        {
            var corrected = corrections.Where(c => c.ProductId == p).Sum(c => c.Quantity);
            var received = Move(p, StockMovementKind.Receipt);
            var sold = -Move(p, StockMovementKind.Sale);
            var adjusted = Move(p, StockMovementKind.Adjustment) - corrections.Where(c => c.ProductId == p && c.InMonth).Sum(c => c.Quantity);
            var open = opening.GetValueOrDefault(p);
            var book = open + received - sold + adjusted;
            var d = count.FirstOrDefault(c => c.ProductId == p) is { } c ? c.CountedQuantity - c.BookQuantity : 0;
            var line = new SettlementLineValues(p, open, received, sold, adjusted, book, book + d, d, corrected);
            if (line is { Opening: 0, Received: 0, Sold: 0, Adjusted: 0, BookClosing: 0, Counted: 0, Corrected: 0 }) continue;
            lines.Add(line);
        }

        var revenue = await SalesQuery.ValidLines(db).Where(l => l.Visit.RepId == repId && l.Visit.BusinessDate >= start && l.Visit.BusinessDate < end).SumAsync(l => l.Amount, ct);
        var visits = await SalesQuery.ValidVisits(db.Visits).CountAsync(v => v.RepId == repId && v.BusinessDate >= start && v.BusinessDate < end, ct);
        var receipts = await db.StockReceipts.CountAsync(r => r.RepId == repId && !r.IsDeleted && r.BusinessDate >= start && r.BusinessDate < end, ct);
        var prev = start.AddMonths(-1);
        var prevApproved = await db.MonthlySettlements.AnyAsync(x => x.RepId == repId && x.Year == prev.Year && x.Month == prev.Month && x.Status == SettlementStatus.Approved, ct);
        return new SettlementFigures(lines, revenue, visits, receipts, opening.Count > 0 && !prevApproved);
    }

    /// <summary>Tên theo kế hoạch: chỉ các dòng của <see cref="ComputeAsync"/>.</summary>
    public async Task<IReadOnlyList<SettlementLineValues>> ComputeLinesAsync(Guid repId, int year, int month, int? settlementId, CancellationToken ct = default) =>
        (await ComputeAsync(repId, year, month, settlementId, ct)).Lines;

    /// <summary>
    /// Lập hoặc làm mới bản nháp (BR-73). Draft: ghi đè số. Chờ ký hoặc đã ký mà số đổi: về Draft, bỏ chữ ký, nhật ký ghi "Số liệu thay đổi sau khi gửi ký".
    /// Đã duyệt hoặc tháng đã chốt sổ: giữ nguyên.
    /// </summary>
    public async Task<MonthlySettlement> CreateOrRefreshDraftAsync(Guid repId, int year, int month, CancellationToken ct = default)
    {
        var st = await db.MonthlySettlements.Include(x => x.Lines).FirstOrDefaultAsync(x => x.RepId == repId && x.Year == year && x.Month == month, ct);
        if (st?.Status == SettlementStatus.Approved) return st;
        if (await db.MonthCloses.AnyAsync(c => c.Year == year && c.Month == month && c.Status == MonthCloseStatus.Closed, ct))
            return st ?? throw new MonthLockedException(year, month);
        var f = await ComputeAsync(repId, year, month, st?.Id, ct);
        var now = clock.UtcNow;
        if (st is null)
        {
            st = new MonthlySettlement { RepId = repId, Year = year, Month = month, Status = SettlementStatus.Draft, CreatedAtUtc = now, UpdatedAtUtc = now };
            Apply(st, f);
            db.MonthlySettlements.Add(st);
            await db.SaveChangesAsync(ct);
            return st;
        }
        if (Same(st, f)) return st;
        Apply(st, f);
        if (st.Status is SettlementStatus.WaitingRep or SettlementStatus.Signed)
        {
            (st.Status, st.RepSignaturePhotoId, st.RepSignedAtUtc, st.SentAtUtc) = (SettlementStatus.Draft, null, null, null);
            audit.Reason = ChangedAfterSend;
        }
        st.UpdatedAtUtc = now;
        await db.SaveChangesAsync(ct);
        return st;
    }

    private static bool Same(MonthlySettlement st, SettlementFigures f) =>
        st.TotalRevenue == f.Revenue && st.VisitCount == f.Visits && st.ReceiptCount == f.Receipts && st.IsProvisionalOpening == f.ProvisionalOpening
        && st.Lines.Count == f.Lines.Count
        && f.Lines.All(v => st.Lines.FirstOrDefault(l => l.ProductId == v.ProductId) is { } l
            && (l.Opening, l.Received, l.Sold, l.Adjusted, l.BookClosing, l.Counted, l.Difference, l.Corrected)
            == (v.Opening, v.Received, v.Sold, v.Adjusted, v.BookClosing, v.Counted, v.Difference, v.Corrected));

    private void Apply(MonthlySettlement st, SettlementFigures f)
    {
        (st.TotalRevenue, st.VisitCount, st.ReceiptCount, st.IsProvisionalOpening) = (f.Revenue, f.Visits, f.Receipts, f.ProvisionalOpening);
        foreach (var gone in st.Lines.Where(l => f.Lines.All(v => v.ProductId != l.ProductId)).ToList())
        {
            st.Lines.Remove(gone);
            if (gone.Id != 0) db.MonthlySettlementLines.Remove(gone); // dòng tính lại từ chứng từ, không phải chứng từ
        }
        foreach (var v in f.Lines)
        {
            var l = st.Lines.FirstOrDefault(x => x.ProductId == v.ProductId);
            if (l is null) st.Lines.Add(l = new MonthlySettlementLine { ProductId = v.ProductId });
            (l.Opening, l.Received, l.Sold, l.Adjusted, l.BookClosing, l.Counted, l.Difference, l.Corrected)
                = (v.Opening, v.Received, v.Sold, v.Adjusted, v.BookClosing, v.Counted, v.Difference, v.Corrected);
        }
    }

    /// <summary>SHA-256 (hex) của số đối chiếu, theo thứ tự sản phẩm; để biết chứng từ có đổi sau khi duyệt không.</summary>
    public static string Hash(SettlementFigures f)
    {
        var sb = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"{f.Revenue}|{f.Visits}|{f.Receipts}"));
        foreach (var l in f.Lines.OrderBy(l => l.ProductId))
            sb.Append(CultureInfo.InvariantCulture, $";{l.ProductId}:{l.Opening}:{l.Received}:{l.Sold}:{l.Adjusted}:{l.BookClosing}:{l.Counted}:{l.Difference}:{l.Corrected}");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString())));
    }

    /// <summary>Bản đối chiếu trong phạm vi người xem, kèm dòng và sản phẩm; null khi không thấy.</summary>
    public Task<MonthlySettlement?> GetSettlementAsync(UserScope s, int id, CancellationToken ct = default) =>
        scope.ByRep(s, db.MonthlySettlements).Include(x => x.Rep).ThenInclude(u => u.Branch).Include(x => x.Lines).ThenInclude(l => l.Product).FirstOrDefaultAsync(x => x.Id == id, ct);

    private async Task<MonthlySettlement> LoadAsync(UserScope s, int id, CancellationToken ct) =>
        await scope.ByRep(s, db.MonthlySettlements).Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id, ct) ?? throw new ForbiddenException(SettlementNotFound);

    /// <summary>Lập phiếu điều chỉnh theo kiểm kê (BR-73, BR-26): một phiếu lý do CountCorrection, mỗi dòng = phần chênh lệch còn lại, ghi 23:59:59 ngày cuối tháng (giờ VN).</summary>
    public async Task<(StockAdjustment? Adjustment, string? Error)> CreateCorrectionAsync(UserScope s, int id, CancellationToken ct = default)
    {
        s.Require(Perm.SettlementManage, CannotManage);
        var st = await LoadAsync(s, id, ct);
        if (st.Status != SettlementStatus.Draft) return (null, NotDraft);
        st = await CreateOrRefreshDraftAsync(st.RepId, st.Year, st.Month, ct);
        var lines = st.Lines.Where(l => l.Remaining != 0).ToList();
        if (lines.Count == 0) return (null, NothingToCorrect);

        var last = MonthClose.LastDay(st.Year, st.Month);
        var note = $"Điều chỉnh theo kiểm kê tháng {st.Month:00}/{st.Year}";
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        await RepLock.AcquireAsync(db, st.RepId, ct);
        var adj = new StockAdjustment
        {
            ClientId = Guid.NewGuid(), RepId = st.RepId, AdjustedAtUtc = clock.FromLocal(last.ToDateTime(new TimeOnly(23, 59, 59))), BusinessDate = last,
            Reason = AdjustmentReason.CountCorrection, Note = note, CreatedById = s.UserId, MonthlySettlementId = st.Id,
        };
        foreach (var l in lines) adj.Lines.Add(new StockAdjustmentLine { ProductId = l.ProductId, Quantity = l.Remaining });
        db.StockAdjustments.Add(adj);
        audit.Reason = note;
        await db.SaveChangesAsync(ct);
        Apply(st, await ComputeAsync(st.RepId, st.Year, st.Month, st.Id, ct));
        st.UpdatedAtUtc = clock.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return (adj, null);
    }

    /// <summary>Gửi chuyên viên yêu cầu giải trình chênh lệch (BR-73): một yêu cầu bổ sung loại đối chiếu tháng; chuyên viên ghi giải trình trên màn kiểm kê.</summary>
    public async Task<string?> RequestExplanationAsync(UserScope s, int id, string? message, CancellationToken ct = default)
    {
        s.Require(Perm.SettlementManage, CannotManage);
        var st = await LoadAsync(s, id, ct);
        if (st.Status == SettlementStatus.Approved) return AlreadyApproved;
        var text = string.IsNullOrWhiteSpace(message) ? $"Giải trình chênh lệch kiểm kê tháng {st.Month:00}/{st.Year}." : message;
        var created = await compliance.CreateRequestsAsync(s, [new ComplianceItemRef(ComplianceIssue.SettlementOpen, st.RepId, "MonthlySettlement", MonthKey(st.Year, st.Month))], text, null, ct);
        return created.Count == 0 ? RequestAlreadyOpen : null;
    }

    /// <summary>Ghi giải trình: chuyên viên (bản của mình) hoặc người có quyền đối chiếu (ghi lại sau khi gọi điện). Chuyên viên ghi thì yêu cầu đang chờ chuyển "đã bổ sung".</summary>
    public async Task<string?> SaveExplanationAsync(UserScope s, int id, string? text, CancellationToken ct = default)
    {
        var st = await LoadAsync(s, id, ct);
        if (s.IsRep ? st.RepId != s.UserId : !s.Can(Perm.SettlementManage)) throw new ForbiddenException(CannotManage);
        if (st.Status == SettlementStatus.Approved) return AlreadyApproved;
        var clean = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        if (clean is null) return ExplanationEmpty;
        st.Explanation = clean.Length > 1000 ? clean[..1000] : clean;
        st.UpdatedAtUtc = clock.UtcNow;
        if (s.IsRep) await MarkRequestAsync(st, SupplementStatus.Responded, st.Explanation);
        await db.SaveChangesAsync(ct);
        return null;
    }

    private async Task MarkRequestAsync(MonthlySettlement st, SupplementStatus to, string? note)
    {
        var key = MonthKey(st.Year, st.Month);
        var reqs = await db.SupplementRequests.Where(r => r.RepId == st.RepId && r.CheckCode == ComplianceIssue.SettlementOpen && r.EntityType == "MonthlySettlement" && r.EntityId == key
            && (r.Status == SupplementStatus.Open || r.Status == SupplementStatus.Returned || (to == SupplementStatus.Closed && r.Status == SupplementStatus.Responded))).ToListAsync();
        foreach (var r in reqs)
        {
            r.Status = to;
            if (to == SupplementStatus.Responded) (r.RespondedAtUtc, r.ResponseNote) = (clock.UtcNow, note);
            else (r.ClosedAtUtc, r.ClosedById) = (clock.UtcNow, audit.UserId);
        }
    }

    /// <summary>Gửi chuyên viên ký (BR-73): mọi chênh lệch đã điều chỉnh hết; có chênh lệch thì phải có giải trình.</summary>
    public async Task<string?> SendToRepAsync(UserScope s, int id, CancellationToken ct = default)
    {
        s.Require(Perm.SettlementManage, CannotManage);
        var st = await LoadAsync(s, id, ct);
        if (st.Status != SettlementStatus.Draft) return NotDraft;
        st = await CreateOrRefreshDraftAsync(st.RepId, st.Year, st.Month, ct);
        if (st.Lines.Any(l => l.Remaining != 0)) return UncorrectedDifference;
        if (st.Lines.Any(l => l.Difference != 0) && string.IsNullOrWhiteSpace(st.Explanation)) return NeedExplanation;
        (st.Status, st.SentAtUtc, st.UpdatedAtUtc) = (SettlementStatus.WaitingRep, clock.UtcNow, clock.UtcNow);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Chuyên viên ký xác nhận bản đang chờ ký (BR-73). Số đã đổi từ lúc gửi thì về nháp, không nhận chữ ký.</summary>
    public async Task<string?> SignAsync(UserScope s, int id, string? signaturePng, CancellationToken ct = default)
    {
        if (!s.IsRep) throw new ForbiddenException("Chỉ chuyên viên bán hàng ký đối chiếu tháng của mình.");
        var st = await LoadAsync(s, id, ct);
        if (st.RepId != s.UserId) throw new ForbiddenException(SettlementNotFound);
        if (st.Status != SettlementStatus.WaitingRep) return NotWaitingRep;
        if (DayCloseService.ParsePng(signaturePng) is not { } png) return NeedSettlementSignature;
        if (!Same(st, await ComputeAsync(st.RepId, st.Year, st.Month, st.Id, ct)))
        {
            await CreateOrRefreshDraftAsync(st.RepId, st.Year, st.Month, ct);
            return NumbersChanged;
        }
        var sig = await photos.SaveSignatureAsync(s, png, ct);
        if (!sig.Ok) return sig.Error;
        (st.Status, st.RepSignaturePhotoId, st.RepSignedAtUtc, st.UpdatedAtUtc) = (SettlementStatus.Signed, sig.Value!.Id, clock.UtcNow, clock.UtcNow);
        await MarkRequestAsync(st, SupplementStatus.Responded, "Đã ký xác nhận đối chiếu tháng.");
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>
    /// Duyệt bản chuyên viên đã ký (BR-73): tính lại, khác số đã ký thì về nháp; khớp thì lưu mã băm các dòng, đóng yêu cầu bổ sung của bản này,
    /// rồi tính lại KPI tháng để K12 có điểm (BR-115).
    /// </summary>
    public async Task<string?> ApproveAsync(UserScope s, int id, CancellationToken ct = default)
    {
        s.Require(Perm.SettlementManage, CannotManage);
        var st = await LoadAsync(s, id, ct);
        if (st.Status != SettlementStatus.Signed) return st.Status == SettlementStatus.Approved ? AlreadyApproved : NotSigned;
        var f = await ComputeAsync(st.RepId, st.Year, st.Month, st.Id, ct);
        if (!Same(st, f))
        {
            await CreateOrRefreshDraftAsync(st.RepId, st.Year, st.Month, ct);
            return NumbersChanged;
        }
        (st.Status, st.ApprovedById, st.ApprovedAtUtc, st.ApprovedLinesHash, st.UpdatedAtUtc) = (SettlementStatus.Approved, s.UserId, clock.UtcNow, Hash(f), clock.UtcNow);
        await MarkRequestAsync(st, SupplementStatus.Closed, null);
        await db.SaveChangesAsync(ct);
        await kpi.RecomputeAsync(st.RepId, st.Year, st.Month, ct);
        return null;
    }

    /// <summary>Bản đã duyệt còn khớp chứng từ không (so mã băm lúc duyệt với số tính lại). Chưa duyệt thì false.</summary>
    public async Task<bool> IsStillValidAsync(int id, CancellationToken ct = default)
    {
        var st = await db.MonthlySettlements.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (st is not { Status: SettlementStatus.Approved, ApprovedLinesHash: { } hash }) return false;
        return Hash(await ComputeAsync(st.RepId, st.Year, st.Month, st.Id, ct)) == hash;
    }

    /// <summary>
    /// Bảng chuyên viên của tháng (A22) trong phạm vi người xem: chuyên viên làm việc trong tháng, đã kiểm kê chưa, tình trạng đối chiếu.
    /// Có kiểm kê mà chưa có bản đối chiếu (nộp trước khi có phần này) thì lập bản nháp luôn, trừ khi tháng đã chốt sổ.
    /// </summary>
    public async Task<IReadOnlyList<SettlementRow>> ListMonthAsync(UserScope s, int year, int month, int? branchId = null, CancellationToken ct = default)
    {
        var (first, last) = (new DateOnly(year, month, 1), MonthClose.LastDay(year, month));
        var reps = scope.Reps(s).Where(u => (u.StartDate == null || u.StartDate <= last) && (u.EndDate == null || u.EndDate >= first));
        if (branchId is { } b) reps = reps.Where(u => u.BranchId == b);
        var list = await reps.Select(u => new { u.Id, u.FullName, u.BranchId, Branch = u.Branch != null ? u.Branch.Name : "" }).ToListAsync(ct);
        var ids = list.Select(r => r.Id).ToList();
        var counts = await db.StockCounts.AsNoTracking().Where(c => ids.Contains(c.RepId) && c.Year == year && c.Month == month).ToDictionaryAsync(c => c.RepId, c => c.IsLate, ct);
        var closed = await db.MonthCloses.AnyAsync(c => c.Year == year && c.Month == month && c.Status == MonthCloseStatus.Closed, ct);
        var have = await db.MonthlySettlements.Where(x => ids.Contains(x.RepId) && x.Year == year && x.Month == month).Select(x => x.RepId).ToListAsync(ct);
        if (!closed)
            foreach (var rep in counts.Keys.Except(have)) await CreateOrRefreshDraftAsync(rep, year, month, ct);
        var sts = await db.MonthlySettlements.AsNoTracking().Where(x => ids.Contains(x.RepId) && x.Year == year && x.Month == month)
            .Select(x => new { x.RepId, x.Id, x.Status, Diff = x.Lines.Sum(l => Math.Abs(l.Difference)), Rem = x.Lines.Sum(l => Math.Abs(l.Difference - l.Corrected)) })
            .ToDictionaryAsync(x => x.RepId, ct);
        var vi = StringComparer.Create(new CultureInfo("vi-VN"), false);
        return list.Select(r =>
            {
                var st = sts.GetValueOrDefault(r.Id);
                return new SettlementRow(r.Id, r.FullName, r.BranchId, r.Branch, counts.ContainsKey(r.Id), counts.GetValueOrDefault(r.Id), st?.Id, st?.Status, st?.Diff ?? 0, st?.Rem ?? 0);
            })
            .OrderBy(r => r.Status == SettlementStatus.Approved).ThenBy(r => r.BranchName, vi).ThenBy(r => r.RepName, vi).ToList();
    }

    /// <summary>Bản đối chiếu của chuyên viên cho màn kiểm kê điện thoại; null khi chưa có.</summary>
    public Task<MonthlySettlement?> ForRepAsync(Guid repId, int year, int month, CancellationToken ct = default) =>
        db.MonthlySettlements.AsNoTracking().Include(x => x.Lines).ThenInclude(l => l.Product)
            .FirstOrDefaultAsync(x => x.RepId == repId && x.Year == year && x.Month == month, ct);

    /// <summary>Tháng có đối chiếu đang chờ chuyên viên ký (cũ nhất trước); null khi không có.</summary>
    public async Task<(int Year, int Month)?> WaitingForRepAsync(Guid repId, CancellationToken ct = default) =>
        await db.MonthlySettlements.AsNoTracking().Where(x => x.RepId == repId && x.Status == SettlementStatus.WaitingRep)
            .OrderBy(x => x.Year).ThenBy(x => x.Month).Select(x => new { x.Year, x.Month }).FirstOrDefaultAsync(ct) is { } w ? (w.Year, w.Month) : null;
}
