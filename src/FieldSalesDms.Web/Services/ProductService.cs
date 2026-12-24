using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Aliases: mỗi dòng một tên gọi khác. ManualStatus: Ngừng nhận hoặc Ngừng bán; null là theo ngày ra mắt.</summary>
public record ProductInput(int? Id, string? Code, string? Name, string? ShortName, string? Aliases, string? Unit, int PackSize, decimal Price, string? PriceReason,
    bool ShowInReportAlways, DateOnly? LaunchDate, string? Description, string? SellingPoints, ProductStatus? ManualStatus, int SortOrder, Dictionary<string, string?>? CustomFields);

public sealed record FieldProduct(int Id, string Name, decimal Price, string Unit, string? ImagePath, string? SellingPoints, string? Description, bool IsNew, int? DaysLeftAsNew);

/// <summary>Sản phẩm và bảng giá (BR-62, BR-84, BR-145). Lịch sử giá lấy từ nhật ký.</summary>
public class ProductService(AppDbContext db, SettingService settings, CustomFieldService fields, UploadService uploads, IClock clock, IAuditContext audit)
{
    private const string NeedPriceReason = "Hãy ghi lý do đổi giá.";

    public Task<List<Product>> ListAsync(bool includeDiscontinued = false) =>
        db.Products.AsNoTracking().Where(p => includeDiscontinued || p.Status != ProductStatus.Discontinued).OrderBy(p => p.SortOrder).ThenBy(p => p.Name).ToListAsync();

    /// <summary>F11: sản phẩm đang bán, MỚI lên đầu (ra mắt gần nhất trước), rồi theo thứ tự danh mục (BR-84).</summary>
    public async Task<IReadOnlyList<FieldProduct>> ListForFieldAsync(DateOnly today)
    {
        var days = await settings.GetIntAsync("NewProductDays", 90);
        var all = await db.Products.AsNoTracking().Where(p => p.Status != ProductStatus.Discontinued).ToListAsync();
        return all.Where(p => ProductRules.IsOnSale(p, today))
            .Select(p => new FieldProduct(p.Id, p.Name, p.Price, p.Unit, p.ImagePath, p.SellingPoints, p.Description, ProductRules.IsNew(p, today, days), ProductRules.DaysLeftAsNew(p, today, days)))
            .OrderByDescending(p => p.IsNew).ThenByDescending(p => p.IsNew ? all.First(x => x.Id == p.Id).LaunchDate : null)
            .ThenBy(p => all.First(x => x.Id == p.Id).SortOrder).ThenBy(p => p.Name).ToList();
    }

    public Task<Product?> FindAsync(int id) => db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == id);

    public async Task<ServiceResult<int>> SaveAsync(UserScope s, ProductInput input)
    {
        s.EnsureCanEditCatalog();
        var p = input.Id is { } id ? await db.Products.FindAsync(id) : new Product();
        if (p is null) return ServiceResult<int>.Fail("Không tìm thấy sản phẩm này.");
        var (code, name) = (input.Code?.Trim() ?? "", input.Name?.Trim() ?? "");
        var defs = await fields.ActiveAsync(CustomFieldEntity.Product);

        var errors = CustomFieldService.Validate(defs, input.CustomFields);
        if (code.Length is 0 or > 20) errors["Code"] = "Nhập mã sản phẩm, tối đa 20 ký tự.";
        else if (await db.Products.AnyAsync(x => x.Id != p.Id && x.Code.ToLower() == code.ToLower())) errors["Code"] = "Mã sản phẩm này đã có.";
        if (name.Length is 0 or > 100) errors["Name"] = "Nhập tên sản phẩm, tối đa 100 ký tự.";
        if (input.PackSize < 1) errors["PackSize"] = "Số bao trong một cây ít nhất là 1.";
        if (PriceError(input.Price) is { } priceError) errors["Price"] = priceError;
        else if (p.Id != 0 && p.Price != input.Price && string.IsNullOrWhiteSpace(input.PriceReason)) errors["PriceReason"] = NeedPriceReason;
        if (input.ManualStatus is not (null or ProductStatus.StopReceiving or ProductStatus.Discontinued)) errors["ManualStatus"] = "Trạng thái này tự tính theo ngày ra mắt.";
        if (errors.Count > 0) return ServiceResult<int>.Fail(errors);

        (p.Code, p.Name, p.ShortName) = (code, name, input.ShortName?.Trim() is { Length: > 0 } sn ? sn : name);
        p.Aliases = (input.Aliases ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().ToList();
        (p.Unit, p.PackSize, p.Price) = (input.Unit?.Trim() is { Length: > 0 } u ? u : "bao", input.PackSize, input.Price);
        (p.ShowInReportAlways, p.LaunchDate, p.SortOrder) = (input.ShowInReportAlways, input.LaunchDate, input.SortOrder);
        (p.Description, p.SellingPoints) = (Text(input.Description), Text(input.SellingPoints));
        p.CustomFields = CustomFieldService.Merge(p.CustomFields, defs, input.CustomFields);
        p.Status = StatusFor(p.LaunchDate, input.ManualStatus ?? ProductStatus.Regular, clock.BusinessDate(clock.UtcNow), await settings.GetIntAsync("NewProductDays", 90));
        if (p.Id == 0) db.Products.Add(p);
        audit.Reason = Text(input.PriceReason);
        await db.SaveChangesAsync();
        return ServiceResult<int>.Success(p.Id);

        static string? Text(string? v) => v?.Trim() is { Length: > 0 } t ? t : null;
    }

    /// <summary>Đổi giá ngay trên bảng. Trả câu lỗi, hoặc null.</summary>
    public async Task<string?> UpdatePriceAsync(UserScope s, int id, decimal price, string? reason)
    {
        s.EnsureCanEditCatalog();
        if (PriceError(price) is { } error) return error;
        if (string.IsNullOrWhiteSpace(reason)) return NeedPriceReason;
        var p = await db.Products.FindAsync(id);
        if (p is null) return "Không tìm thấy sản phẩm này.";
        p.Price = price;
        audit.Reason = reason.Trim();
        await db.SaveChangesAsync();
        return null;
    }

    public async Task<string?> SetImageAsync(UserScope s, int id, Stream content)
    {
        s.EnsureCanEditCatalog();
        var p = await db.Products.FindAsync(id);
        if (p is null) return "Không tìm thấy sản phẩm này.";
        try { p.ImagePath = await uploads.SaveImageAsync(content, "products"); }
        catch (ArgumentException e) { return e.Message; }
        await db.SaveChangesAsync();
        return null;
    }

    private static string? PriceError(decimal price) =>
        price < 0 ? "Giá không được âm." : price != decimal.Truncate(price) ? "Giá là số nguyên đồng." : price > 100_000_000 ? "Giá quá lớn, kiểm tra lại." : null;

    /// <summary>Trạng thái theo ngày ra mắt; trạng thái ngừng do người đặt thì giữ nguyên (BR-145).</summary>
    public static ProductStatus StatusFor(DateOnly? launch, ProductStatus current, DateOnly today, int newProductDays) =>
        current is ProductStatus.StopReceiving or ProductStatus.Discontinued ? current
        : launch is not { } day ? ProductStatus.Regular
        : day > today ? ProductStatus.Draft
        : today < day.AddDays(newProductDays) ? ProductStatus.New
        : ProductStatus.Regular;
}
