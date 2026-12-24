using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using FieldSalesDms.Web.Services.Import;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public record GeoImportResult(int Provinces, int Communes, int Aliases, IReadOnlyList<string> Errors);

/// <summary>
/// Nạp danh mục địa bàn từ 3 file: provinces.csv (code,name), communes.csv (code,name,province_code),
/// commune_aliases.csv (commune_code,old_name,old_district). Dò theo mã nên chạy lại không nhân đôi.
/// </summary>
public class GeoImportService(AppDbContext db, IConfiguration config)
{
    public Task<GeoImportResult> ImportDefaultAsync() =>
        ImportAsync(config["Seed:GeoFolder"] ?? Path.Combine(AppContext.BaseDirectory, "seed"));

    public async Task<GeoImportResult> ImportAsync(string folder)
    {
        var errors = new List<string>();

        var provinces = await db.Provinces.ToDictionaryAsync(p => p.Code);
        await ReadAsync("provinces.csv", 2, c =>
        {
            if (!provinces.TryGetValue(c[0], out var p)) db.Provinces.Add(provinces[c[0]] = p = new Province { Code = c[0] });
            p.Name = c[1];
            return null;
        });

        var communes = await db.Communes.ToDictionaryAsync(x => x.Code);
        await ReadAsync("communes.csv", 3, c =>
        {
            if (!provinces.TryGetValue(c[2], out var province)) return $"không có tỉnh mã {c[2]}";
            if (!communes.TryGetValue(c[0], out var x)) db.Communes.Add(communes[c[0]] = x = new Commune { Code = c[0] });
            (x.Name, x.SearchText, x.Province) = (c[1], TextSearch.Fold(c[1]), province);
            return null;
        });

        var aliases = (await db.CommuneAliases.Include(a => a.Commune).ToListAsync()).Select(a => (a.Commune.Code, a.OldName, a.OldDistrict ?? "")).ToHashSet();
        await ReadAsync("commune_aliases.csv", 2, c =>
        {
            if (!communes.TryGetValue(c[0], out var x)) return $"không có xã mã {c[0]}";
            var district = c.Length > 2 ? c[2] : "";
            if (aliases.Add((c[0], c[1], district)))
                db.CommuneAliases.Add(new CommuneAlias { Commune = x, OldName = c[1], OldDistrict = district == "" ? null : district });
            return null;
        });

        await db.SaveChangesAsync();
        return new(provinces.Count, communes.Count, aliases.Count, errors);

        // Dòng lỗi thì ghi lại rồi đọc tiếp; row trả về câu lỗi hoặc null
        async Task ReadAsync(string file, int columns, Func<string[], string?> row)
        {
            var path = Path.Combine(folder, file);
            if (!File.Exists(path)) { errors.Add($"Không thấy file {file}."); return; }
            foreach (var (line, cells) in await Csv.ReadAsync(path))
            {
                var error = cells.Length < columns || cells.Take(columns).Any(string.IsNullOrEmpty) ? "thiếu cột" : row(cells);
                if (error is not null) errors.Add($"Dòng {line}: {error} ({file})");
            }
        }
    }
}
