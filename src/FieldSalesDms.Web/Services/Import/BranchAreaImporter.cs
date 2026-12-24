using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Import;

/// <summary>Phân hiệu và khu vực (BR-184 bước 1). Mỗi dòng một khu vực; phân hiệu lặp lại ở nhiều dòng.</summary>
public class BranchAreaImporter(AppDbContext db, ScopeService scope, CatalogService catalog, SalesAreaService areas) : IRowImporter
{
    private const string CommuneKey = "Commune";
    public ImportKind Kind => ImportKind.BranchesAndAreas;

    public IReadOnlyList<ImportField> Fields { get; } =
    [
        new("Branch", "Phân hiệu", "Bắt buộc. Phân hiệu nhiều khu vực thì ghi lại tên ở từng dòng.", "Phân hiệu Lạng Sơn", "tên phân hiệu"),
        new("Province", "Tỉnh", "Bắt buộc với phân hiệu mới.", "Lạng Sơn", "tỉnh/tp", "tên tỉnh"),
        new("Area", "Khu vực", "Để trống nếu chỉ thêm phân hiệu.", "Khu vực 1", "tên khu vực"),
        new("Communes", "Xã, phường phụ trách", "Cách nhau bằng dấu chấm phẩy.", "Vũ Lễ; Vũ Lăng", "xã/phường", "xã", "các xã phụ trách"),
    ];

    public async Task CheckAsync(UserScope s, ImportBatch batch)
    {
        var communes = await CommuneMatcher.LoadAsync(db);
        var branches = (await scope.Branches(s).AsNoTracking().ToListAsync()).ToLookup(b => TextSearch.Fold(b.Name));
        var old = (await scope.SalesAreas(s).AsNoTracking().Include(a => a.Communes).ToListAsync()).ToLookup(a => a.BranchId);
        var provinceOf = new Dictionary<string, int>();
        var seenArea = new Dictionary<(string, string), int>();
        var seenCommune = new Dictionary<(string, int), int>();
        foreach (var r in batch.Rows)
        {
            var key = TextSearch.Fold(r.Get("Branch"));
            var branch = branches[key].FirstOrDefault();
            if (branch is not null) r.Ids["BranchId"] = branch.Id;
            else if (!s.AllBranches) { r.Error($"Không tìm thấy phân hiệu {r.Get("Branch")} trong phạm vi của bạn"); continue; }
            if (r.Get("Branch").Length is 0 or > 100) r.Review("Tên phân hiệu từ 1 đến 100 ký tự");

            var province = branch?.ProvinceId ?? communes.ProvinceId(r.Get("Province")) ?? provinceOf.GetValueOrDefault(key);
            if (province == 0) r.Review(r.Get("Province") == "" ? "Phân hiệu mới cần có tỉnh" : $"Không tìm thấy tỉnh {r.Get("Province")}");
            else if (!provinceOf.TryAdd(key, province) && provinceOf[key] != province) r.Review("Phân hiệu này ghi hai tỉnh khác nhau trong file");
            r.Ids["ProvinceId"] = province;

            var area = r.Get("Area");
            if (area == "") { if (r.Get("Communes") != "") r.Review("Có xã nhưng chưa có tên khu vực"); continue; }
            if (area.Length > 100) r.Review("Tên khu vực tối đa 100 ký tự");
            if (!seenArea.TryAdd((key, TextSearch.Fold(area)), r.No)) r.Error($"Trùng khu vực với dòng {seenArea[(key, TextSearch.Fold(area))]}");
            var same = branch is null ? null : old[branch.Id].FirstOrDefault(a => TextSearch.Fold(a.Name) == TextSearch.Fold(area));
            if (same is not null) { r.Ids["AreaId"] = same.Id; r.Duplicate("Đã có khu vực này, nhập thì chỉ thêm xã còn thiếu"); }

            var n = 0;
            foreach (var name in r.Get("Communes").Split([';', ',', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var m = communes.MatchIn(name, province);
                if (m.CommuneId is not { } id) { r.Review(m.Note!); continue; }
                if (m.Note is not null) r.Fix("Communes", r.Get("Communes"), m.Note);
                if (seenCommune.TryGetValue((key, id), out var at) && at != r.No) r.Error($"Xã {name} đã ở dòng {at}");
                else if (branch is not null && old[branch.Id].FirstOrDefault(a => a.IsActive && a.Id != same?.Id && a.Communes.Any(c => c.CommuneId == id)) is { } taken) r.Error($"Xã {name} đã thuộc khu vực {taken.Name}");
                seenCommune.TryAdd((key, id), r.No);
                r.Ids[CommuneKey + n++] = id;
            }
        }
    }

    public async Task<int> CommitAsync(UserScope s, ImportBatch batch, IReadOnlyList<ImportRow> rows)
    {
        var created = new Dictionary<string, int>();
        foreach (var r in rows)
        {
            var key = TextSearch.Fold(r.Get("Branch"));
            if (!r.Ids.TryGetValue("BranchId", out var branch) && !created.TryGetValue(key, out branch))
                created[key] = branch = (await catalog.SaveBranchAsync(s, new(null, r.Get("Branch"), r.Ids["ProvinceId"], true))).OrThrow(r);
            if (r.Get("Area") == "") continue;
            var communes = r.Ids.Where(x => x.Key.StartsWith(CommuneKey)).Select(x => x.Value).ToArray();
            SalesAreaInput input = new(null, r.Get("Area"), branch, 0, true, communes);
            if (r.Ids.TryGetValue("AreaId", out var id))
            {
                var a = await scope.SalesAreas(s).AsNoTracking().Include(x => x.Communes).SingleAsync(x => x.Id == id);
                input = new(id, a.Name, a.BranchId, a.SortOrder, a.IsActive, [.. a.Communes.Select(c => c.CommuneId).Union(communes)]);
            }
            (await areas.SaveAsync(s, input)).OrThrow(r);
        }
        return rows.Count;
    }
}
