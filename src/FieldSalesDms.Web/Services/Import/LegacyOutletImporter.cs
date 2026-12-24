using System.Globalization;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Import;

/// <summary>Danh sách khách hàng từ sổ cũ (BR-152). Options: rep là chuyên viên đang giữ sổ, month là tháng của số liệu (yyyy-MM).</summary>
public class LegacyOutletImporter(AppDbContext db, ScopeService scope, SalesAreaService areas, OutletService outlets, IClock clock) : IRowImporter
{
    public ImportKind Kind => ImportKind.LegacyOutlets;
    public bool HasProductColumns => true;
    public bool CanCreateDuplicate => true;

    public IReadOnlyList<ImportField> Fields { get; } =
    [
        new("Name", "Tên khách hàng", "Bắt buộc. Ghi đủ tên cửa hàng.", "Tạp hóa Hồng Nhung", "tên kh", "khách hàng", "tên điểm bán", "điểm bán"),
        new("Owner", "Chủ", "Không bắt buộc.", "Nguyễn Thị Đào", "tên chủ", "chủ cửa hàng"),
        new("Phone", "Điện thoại", "Gõ thế nào cũng được, phần mềm tự sửa số 11 số cũ.", "0912 345 678", "sđt", "số điện thoại", "đt"),
        new("Address", "Địa chỉ", "Số nhà, thôn, chợ. Không bắt buộc.", "Chợ Trung tâm"),
        new("Commune", "Phường/Xã", "Tên mới hoặc tên trước sáp nhập 7/2025.", "Vũ Lễ", "xã", "phường", "xã/phường"),
        new("Province", "Tỉnh/TP", "Tên tỉnh.", "Lạng Sơn", "tỉnh/t.phố", "tỉnh", "tỉnh thành"),
        new("Visits", "Số lần chăm sóc", "Số lần ghé trong tháng. Không bắt buộc.", "4", "số lần ghé"),
    ];

    public async Task CheckAsync(UserScope s, ImportBatch batch)
    {
        var communes = await CommuneMatcher.LoadAsync(db);
        var mine = (await scope.Communes(s).Select(c => c.Id).ToListAsync()).ToHashSet();
        var known = await ByPhoneAsync(s);
        var seen = new Dictionary<string, int>();
        foreach (var r in batch.Rows)
        {
            var name = r.Get("Name");
            if (name.Length < 3 || name.EndsWith('…') || name.EndsWith("...")) r.Review("Cần bổ sung tên");
            else if (name.Length > 150) r.Review("Tên dài quá 150 ký tự");
            if (r.Get("Owner").Length > 100 || r.Get("Address").Length > 300) r.Review("Tên chủ hoặc địa chỉ quá dài");
            if (ExcelSheetReader.Whole(r.Get("Visits")) is -1) r.Review($"Số lần chăm sóc \"{r.Get("Visits")}\" không phải số");

            var phone = r.CheckPhone("Phone");
            if (r.Get("Phone") == "") r.Messages.Add("Chưa có số điện thoại");

            var c = communes.Match(r.Get("Commune"), r.Get("Province"));
            if (c.CommuneId is null) r.Review(c.Kind == CommuneMatchKind.Empty ? "Chưa có phường, xã" : c.Note!);
            else if (!mine.Contains(c.CommuneId.Value)) r.Error("Xã, phường này không thuộc phân hiệu bạn phụ trách");
            else
            {
                r.Ids["CommuneId"] = c.CommuneId.Value;
                if (c.Note is not null) r.Fix("Commune", r.Get("Commune"), c.Note);
            }

            if (phone is not { } p) continue;
            if (known.TryGetValue(p, out var dup)) { r.Ids["OutletId"] = dup.Id; r.Duplicate($"Trùng số với {dup.Name}"); }
            else if (seen.TryGetValue(p, out var no)) r.Duplicate($"Trùng số với dòng {no}");
            seen.TryAdd(p, r.No);
        }
    }

    public async Task<int> CommitAsync(UserScope s, ImportBatch batch, IReadOnlyList<ImportRow> rows)
    {
        Guid? rep = Guid.TryParse(batch.Options.GetValueOrDefault("rep"), out var g) ? g : null;
        if (rep is not null && !await scope.Reps(s).AnyAsync(u => u.Id == rep)) throw new ImportFileException("Chọn một chuyên viên đang làm việc.");
        DateOnly? month = DateOnly.TryParseExact(batch.Options.GetValueOrDefault("month"), "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out var m) ? m : null;
        var today = clock.BusinessDate(clock.UtcNow);
        var byPhone = new Dictionary<string, Outlet>();
        var repOf = new Dictionary<int, Guid?>();
        foreach (var r in rows)
        {
            var phone = Text(r, "Phone");
            Outlet? o = null;
            if (r.Status == ImportRowStatus.PossibleDuplicate && r.Action == ImportRowAction.Merge)
                o = r.Ids.TryGetValue("OutletId", out var id) ? await scope.Outlets(s).SingleAsync(x => x.Id == id) : byPhone.GetValueOrDefault(phone!);
            if (o is null)
            {
                var commune = r.Ids["CommuneId"];
                if (rep is null && !repOf.ContainsKey(commune)) repOf[commune] = await areas.PrimaryRepOfCommuneAsync(commune, today);
                o = new Outlet { Code = await outlets.NextCodeAsync(), Name = r.Get("Name"), Phone = phone, CommuneId = commune, AssignedRepId = rep ?? repOf[commune], CreatedById = s.UserId };
                db.Outlets.Add(o);
            }
            // Gộp thì chỉ điền ô còn trống, không ghi đè
            o.OwnerName ??= Text(r, "Owner");
            o.Address ??= Text(r, "Address");
            if (phone is not null) byPhone.TryAdd(phone, o);
            if (month is { } at)
                foreach (var (product, quantity) in ImportService.Quantities(batch, r))
                    db.LegacyMonthlySales.Add(new LegacyMonthlySale { Outlet = o, Month = at, ProductId = product, Quantity = quantity, VisitCount = ExcelSheetReader.Whole(r.Get("Visits")) ?? 0, ImportBatchId = batch.Id });
        }
        await db.SaveChangesAsync();
        return rows.Count;
    }

    private async Task<Dictionary<string, (int Id, string Name)>> ByPhoneAsync(UserScope s) =>
        (await scope.Outlets(s).Where(o => o.Phone != null || o.SecondaryPhone != null).OrderBy(o => o.Id).Select(o => new { o.Id, o.Name, o.Phone, o.SecondaryPhone }).ToListAsync())
        .SelectMany(o => new[] { o.Phone, o.SecondaryPhone }.Where(p => p is not null).Select(p => (Phone: p!, o.Id, o.Name)))
        .DistinctBy(x => x.Phone).ToDictionary(x => x.Phone, x => (x.Id, x.Name));

    private static string? Text(ImportRow r, string field) => r.Get(field) is { Length: > 0 } v ? v : null;
}
