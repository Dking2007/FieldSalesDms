using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Quantities: số bao theo sản phẩm, ô để trống thì không gửi. Reason bắt buộc khi sửa.</summary>
public record ShipmentInput(int? Id, int DistributorId, DateOnly? ShippedOn, string? CompanyDocNo, IReadOnlyDictionary<int, int> Quantities, string? Reason = null);
public record SalesReportInput(int? Id, int DistributorId, DateOnly? FromDate, DateOnly? ToDate, DateOnly? ReceivedOn, IReadOnlyDictionary<int, int> Quantities, string? Reason = null);

/// <summary>Ghi số của nhà phân phối: công ty xuất (BR-188), báo bán ra (BR-189). Xóa là xóa mềm, có lý do (BR-60, BR-61).</summary>
public class DistributorEntryService(AppDbContext db, ScopeService scope, IClock clock, IAuditContext audit)
{
    private const string NeedReason = "Hãy ghi lý do sửa.";
    private DateOnly Today => clock.BusinessDate(clock.UtcNow);

    public IQueryable<DistributorShipment> Shipments(UserScope s) =>
        db.DistributorShipments.Where(x => !x.IsDeleted && scope.Distributors(s).Any(d => d.Id == x.DistributorId));

    public IQueryable<DistributorSalesReport> Reports(UserScope s) =>
        db.DistributorSalesReports.Where(x => !x.IsDeleted && scope.Distributors(s).Any(d => d.Id == x.DistributorId));

    public async Task<ServiceResult<int>> SaveShipmentAsync(UserScope s, ShipmentInput input)
    {
        s.EnsureCanEditCatalog();
        var x = input.Id is { } id ? await Shipments(s).Include(e => e.Lines).ThenInclude(l => l.Product).SingleOrDefaultAsync(e => e.Id == id)
            : new DistributorShipment { CreatedById = s.UserId, CreatedAtUtc = clock.UtcNow };
        if (x is null) return ServiceResult<int>.Fail("Không tìm thấy phiếu này.");

        var (distributor, products, errors) = await CheckAsync(s, input.DistributorId, input.Quantities, input.Id is not null, x.DistributorId, input.Reason);
        if (input.Quantities.Values.Any(q => q <= 0)) errors["Quantities"] = "Số bao phải lớn hơn 0.";
        var no = input.CompanyDocNo?.Trim() ?? "";
        if (no.Length is 0 or > 40) errors["CompanyDocNo"] = "Nhập số phiếu xuất của công ty, tối đa 40 ký tự.";
        else if (await db.DistributorShipments.FirstOrDefaultAsync(e => !e.IsDeleted && e.Id != x.Id && e.DistributorId == input.DistributorId && e.CompanyDocNo.ToLower() == no.ToLower()) is { } same)
            errors["CompanyDocNo"] = $"Số phiếu {no} đã ghi ngày {same.ShippedOn:dd/MM/yyyy}.";
        if (input.ShippedOn is null) errors["ShippedOn"] = "Chọn ngày xuất.";
        else if (input.ShippedOn > Today) errors["ShippedOn"] = "Ngày xuất không được sau hôm nay.";
        if (errors.Count > 0) return ServiceResult<int>.Fail(errors);

        (x.Distributor, x.ShippedOn, x.CompanyDocNo) = (distributor!, input.ShippedOn!.Value, no);
        foreach (var gone in x.Lines.Where(l => !input.Quantities.ContainsKey(l.ProductId)).ToList()) x.Lines.Remove(gone);
        foreach (var p in products)
        {
            var line = x.Lines.SingleOrDefault(l => l.ProductId == p.Id);
            if (line is null) x.Lines.Add(line = new DistributorShipmentLine { Product = p, DistributorShipment = x });
            line.Quantity = input.Quantities[p.Id];
        }
        if (x.Id == 0) db.DistributorShipments.Add(x);
        return await SaveAsync(input.Reason, () => x.Id);
    }

    public async Task<ServiceResult<int>> SaveReportAsync(UserScope s, SalesReportInput input)
    {
        s.EnsureCanEditCatalog();
        var x = input.Id is { } id ? await Reports(s).Include(e => e.Lines).ThenInclude(l => l.Product).SingleOrDefaultAsync(e => e.Id == id)
            : new DistributorSalesReport { CreatedById = s.UserId, CreatedAtUtc = clock.UtcNow };
        if (x is null) return ServiceResult<int>.Fail("Không tìm thấy báo cáo này.");

        var (distributor, products, errors) = await CheckAsync(s, input.DistributorId, input.Quantities, input.Id is not null, x.DistributorId, input.Reason);
        if (input.Quantities.Values.Any(q => q < 0)) errors["Quantities"] = "Số bao không được âm.";
        if (input.FromDate is not { } from || input.ToDate is not { } to) errors["FromDate"] = "Chọn kỳ bán ra, từ ngày nào đến ngày nào.";
        else if (from > to) errors["FromDate"] = "Ngày bắt đầu phải trước hoặc bằng ngày kết thúc.";
        else if (await db.DistributorSalesReports.FirstOrDefaultAsync(e => !e.IsDeleted && e.Id != x.Id && e.DistributorId == input.DistributorId && e.FromDate <= to && e.ToDate >= from) is { } same)
            errors["FromDate"] = $"Kỳ này trùng với báo cáo {same.FromDate:dd/MM/yyyy} – {same.ToDate:dd/MM/yyyy} đã ghi.";
        if (input.ReceivedOn is null) errors["ReceivedOn"] = "Chọn ngày nhận báo cáo.";
        else if (input.ReceivedOn < input.ToDate) errors["ReceivedOn"] = "Ngày nhận báo cáo phải sau ngày cuối kỳ.";
        else if (input.ReceivedOn > Today) errors["ReceivedOn"] = "Ngày nhận báo cáo không được sau hôm nay.";
        if (errors.Count > 0) return ServiceResult<int>.Fail(errors);

        (x.Distributor, x.FromDate, x.ToDate, x.ReceivedOn) = (distributor!, input.FromDate!.Value, input.ToDate!.Value, input.ReceivedOn!.Value);
        foreach (var gone in x.Lines.Where(l => !input.Quantities.ContainsKey(l.ProductId)).ToList()) x.Lines.Remove(gone);
        foreach (var p in products)
        {
            var line = x.Lines.SingleOrDefault(l => l.ProductId == p.Id);
            if (line is null) x.Lines.Add(line = new DistributorSalesReportLine { Product = p, DistributorSalesReport = x });
            line.Quantity = input.Quantities[p.Id];
        }
        if (x.Id == 0) db.DistributorSalesReports.Add(x);
        return await SaveAsync(input.Reason, () => x.Id);
    }

    public async Task<string?> DeleteShipmentAsync(UserScope s, int id, string? reason)
    {
        s.EnsureCanEditCatalog();
        if (string.IsNullOrWhiteSpace(reason)) return "Hãy ghi lý do xóa.";
        if (await Shipments(s).SingleOrDefaultAsync(e => e.Id == id) is not { } x) return "Không tìm thấy phiếu này.";
        (x.IsDeleted, x.DeletedAtUtc, x.DeletedById) = (true, clock.UtcNow, s.UserId);
        return (await SaveAsync(reason, () => id)).Error;
    }

    public async Task<string?> DeleteReportAsync(UserScope s, int id, string? reason)
    {
        s.EnsureCanEditCatalog();
        if (string.IsNullOrWhiteSpace(reason)) return "Hãy ghi lý do xóa.";
        if (await Reports(s).Include(e => e.Distributor).SingleOrDefaultAsync(e => e.Id == id) is not { } x) return "Không tìm thấy báo cáo này.";
        (x.IsDeleted, x.DeletedAtUtc, x.DeletedById) = (true, clock.UtcNow, s.UserId);
        return (await SaveAsync(reason, () => id)).Error;
    }

    /// <summary>Phần kiểm chung của hai loại: nhà phân phối, sản phẩm, lý do khi sửa.</summary>
    private async Task<(Distributor? Distributor, List<Product> Products, Dictionary<string, string> Errors)> CheckAsync(
        UserScope s, int distributorId, IReadOnlyDictionary<int, int> quantities, bool editing, int oldDistributorId, string? reason)
    {
        var errors = new Dictionary<string, string>();
        var d = await scope.Distributors(s).SingleOrDefaultAsync(x => x.Id == distributorId);
        if (d is null) errors["DistributorId"] = "Chọn nhà phân phối.";
        // Sửa số cũ của nhà phân phối đã ngừng thì vẫn được
        else if (d.Status != DistributorStatus.Active && d.Id != oldDistributorId) errors["DistributorId"] = "Chỉ nhà phân phối đang hoạt động mới được ghi số.";
        var products = await db.Products.Where(p => quantities.Keys.Contains(p.Id)).ToListAsync();
        if (products.Count == 0) errors["Quantities"] = "Hãy nhập ít nhất một sản phẩm.";
        if (editing && string.IsNullOrWhiteSpace(reason)) errors["Reason"] = NeedReason;
        return (d, products, errors);
    }

    private async Task<ServiceResult<int>> SaveAsync(string? reason, Func<int> id)
    {
        audit.Reason = string.IsNullOrWhiteSpace(reason) ? audit.Reason : reason.Trim();
        await db.SaveChangesAsync();
        return ServiceResult<int>.Success(id());
    }
}
