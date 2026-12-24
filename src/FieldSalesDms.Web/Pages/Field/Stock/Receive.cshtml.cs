using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace FieldSalesDms.Web.Pages.Field.Stock;

/// <summary>
/// Phiếu nhận hàng, ba màn lần lượt (BR-22): nơi lấy hàng → ảnh phiếu xuất → loại và số bao.
/// Dữ liệu các bước trước đi kèm form dưới dạng ô ẩn; máy chủ kiểm lại ở mỗi bước và khi lưu.
/// </summary>
public class ReceiveModel(StockService stock, SettingService settings, ScopeService scope) : PageModel
{
    public sealed class LineInput
    {
        public int ProductId { get; set; }
        public int Quantity { get; set; }
    }

    public sealed record ProductRow(int Id, string Name, string? ImagePath, int OnHand);

    [BindProperty] public Guid ClientId { get; set; }
    [BindProperty] public int? DistributorId { get; set; }
    [BindProperty] public int? WarehouseId { get; set; }
    [BindProperty] public Guid? PhotoId { get; set; }
    [BindProperty] public List<LineInput> Lines { get; set; } = [];
    [BindProperty] public string? DocumentNo { get; set; }
    [BindProperty] public string? Note { get; set; }
    [BindProperty] public bool GoiY { get; set; }
    /// <summary>Tọa độ giữ dạng chữ: form đọc số theo kiểu Việt Nam nên "21.85" sẽ thành 2185.</summary>
    [BindProperty] public string? Lat { get; set; }
    [BindProperty] public string? Lng { get; set; }

    public int Step { get; private set; } = 1;
    public List<Distributor> Distributors { get; private set; } = [];
    public List<ProductRow> Products { get; private set; } = [];
    public IReadOnlyList<int> Chips { get; private set; } = [];
    public string? RestockNote { get; private set; }

    public Distributor? Chosen => Distributors.FirstOrDefault(d => d.Id == DistributorId);
    public DistributorWarehouse? ChosenWarehouse => Chosen?.Warehouses.FirstOrDefault(w => w.Id == WarehouseId);
    public int Total => Lines.Where(l => l.Quantity > 0).Sum(l => l.Quantity);
    public int QuantityOf(int productId) => Lines.Where(l => l.ProductId == productId && l.Quantity > 0).Sum(l => l.Quantity);
    public string? Error(string key) => ModelState.TryGetValue(key, out var e) ? e.Errors.FirstOrDefault()?.ErrorMessage : null;

    public async Task OnGetAsync(int? npp, [FromQuery(Name = "goi-y")] string? goiY, [FromQuery(Name = "lat")] string? lat, [FromQuery(Name = "lng")] string? lng)
    {
        var s = await scope.CurrentAsync();
        (ClientId, GoiY, Lat, Lng) = (Guid.NewGuid(), goiY is "1" or "true", lat, lng);
        await LoadPlacesAsync(s);
        var (la, ln) = Position();
        var radius = await settings.GetIntAsync("FamiliarPlaceRadiusMeters", 150);
        var last = await stock.LastPlaceAsync(s.UserId);

        DistributorId = npp is { } n && Distributors.Any(d => d.Id == n) ? n
            : StockService.PickDefaultDistributor(Distributors.SelectMany(Points).ToList(), last?.DistributorId, la, ln, radius);
        if (Chosen is { } d)
            WarehouseId = d.Warehouses.Count == 1 ? d.Warehouses[0].Id
                : StockService.PickDefaultDistributor(d.Warehouses.Select(w => (w.Id, w.Lat, w.Lng)).ToList(), last?.DistributorId == d.Id ? last?.WarehouseId : null, la, ln, radius);
    }

    /// <summary>Bước 1 xong: kiểm nơi lấy hàng rồi mở màn chụp ảnh.</summary>
    public async Task<IActionResult> OnPostPhotoAsync()
    {
        var s = await scope.CurrentAsync();
        await LoadPlacesAsync(s);
        ModelState.Clear();
        if (!CheckPlace()) return Page();
        Step = 2;
        return Page();
    }

    /// <summary>Bước 2 xong: phải có ảnh phiếu xuất mới mở màn số bao.</summary>
    public async Task<IActionResult> OnPostLinesAsync()
    {
        var s = await scope.CurrentAsync();
        await LoadPlacesAsync(s);
        ModelState.Clear();
        if (!CheckPlace()) return Page();
        Step = 2;
        if (await stock.CheckReceiptPhotoAsync(s, PhotoId) is { } err)
        {
            ModelState.AddModelError(nameof(PhotoId), err);
            return Page();
        }
        await OpenLinesAsync(s);
        return Page();
    }

    /// <summary>Quay lại bước trước. Về bước 1 là để đổi nơi lấy hàng nên phải chụp lại ảnh (BR-22).</summary>
    public async Task<IActionResult> OnPostBackAsync(int to)
    {
        var s = await scope.CurrentAsync();
        await LoadPlacesAsync(s);
        ModelState.Clear();
        Step = to == 2 ? 2 : 1;
        if (Step == 1) PhotoId = null;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var s = await scope.CurrentAsync();
        ModelState.Clear();
        var (lat, lng) = Position();
        var result = await stock.CreateReceiptAsync(s, new NewReceipt(ClientId, DistributorId ?? 0, WarehouseId ?? 0, PhotoId ?? Guid.Empty, DocumentNo, Note,
            Lines.Select(l => new ReceiptLineInput(l.ProductId, l.Quantity)).ToList(), lat, lng));
        if (result.Ok)
        {
            Response.Headers.Location = $"/field/hang?vua-nhan={result.Value!.Id}";
            return StatusCode(StatusCodes.Status303SeeOther);
        }

        this.Check(result, "");
        await LoadPlacesAsync(s);
        Step = result.Errors.ContainsKey(nameof(DistributorId)) || result.Errors.ContainsKey(nameof(WarehouseId)) ? 1
            : result.Errors.ContainsKey(nameof(PhotoId)) ? 2 : 3;
        if (Step == 3) await OpenLinesAsync(s);
        return Page();
    }

    private bool CheckPlace()
    {
        if (Chosen is null) ModelState.AddModelError(nameof(DistributorId), DistributorId is null ? "Chọn nhà phân phối lấy hàng." : StockService.InactiveDistributor);
        else if (ChosenWarehouse is null) ModelState.AddModelError(nameof(WarehouseId), StockService.NoWarehouse);
        return ModelState.IsValid;
    }

    private async Task LoadPlacesAsync(UserScope s) => Distributors = await stock.ReceivableDistributorsAsync(s);

    private async Task OpenLinesAsync(UserScope s)
    {
        Step = 3;
        var chips = (await settings.GetAsync("QuantityChips") ?? "5,10,20,50").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        Chips = chips.Select(c => int.TryParse(c, out var v) ? v : 0).Where(v => v > 0).ToList();
        var onHand = await stock.GetOnHandAsync(s.UserId);
        Products = (await stock.ReceivableProductsAsync()).Select(p => new ProductRow(p.Id, p.Name, p.ImagePath, onHand.GetValueOrDefault(p.Id))).ToList();
        if (GoiY && Total == 0)
        {
            var plan = await stock.SuggestRestockAsync(s.UserId);
            Lines = plan.QtyByProduct.Select(x => new LineInput { ProductId = x.Key, Quantity = x.Value }).ToList();
            RestockNote = plan.QtyByProduct.Count > 0 ? "Đã điền sẵn số nên nhập, sửa lại nếu cần. " + plan.Explanation : plan.Explanation;
        }
    }

    private (double? Lat, double? Lng) Position()
    {
        var (la, ln, err) = GeoPoint.Parse(Lat, Lng);
        return err is null ? (la, ln) : (null, null);
    }

    /// <summary>Khoảng cách tới nơi này để hiện cạnh tên, khi có vị trí.</summary>
    public string? DistanceText(double? lat, double? lng)
    {
        var (la, ln) = Position();
        if (la is null || ln is null || lat is null || lng is null) return null;
        var m = Geo.DistanceMeters(la.Value, ln.Value, lat.Value, lng.Value);
        return m < 1000 ? $"cách {Math.Round(m / 10) * 10:0} m" : $"cách {m / 1000:0.#} km";
    }

    public string? DistanceText(Distributor d)
    {
        var (la, ln) = Position();
        if (la is null || ln is null) return null;
        var points = Points(d).Where(p => p.Lat is not null && p.Lng is not null).ToList();
        if (points.Count == 0) return null;
        var best = points.MinBy(p => Geo.DistanceMeters(la.Value, ln.Value, p.Lat!.Value, p.Lng!.Value));
        return DistanceText(best.Lat, best.Lng);
    }

    /// <summary>Các điểm của một nhà phân phối: từng kho có vị trí, và vị trí của chính nhà phân phối.</summary>
    private static IEnumerable<(int Id, double? Lat, double? Lng)> Points(Distributor d) =>
        d.Warehouses.Select(w => (d.Id, w.Lat, w.Lng)).Append((d.Id, d.Lat, d.Lng));
}
