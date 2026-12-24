using System.Text.RegularExpressions;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

public enum CommuneMatchKind { Exact, ByOldName, Ambiguous, NotFound, Empty }

public record CommuneMatch(int? CommuneId, CommuneMatchKind Kind, string? Note);

/// <summary>Nhận ra xã/phường từ chữ người ta gõ trong sổ: không dấu, có hay không có "xã", "phường", tên trước sáp nhập.</summary>
public sealed partial class CommuneMatcher
{
    private readonly ILookup<string, Commune> _byName;
    private readonly ILookup<string, CommuneAlias> _byOldName;
    private readonly Dictionary<string, int> _provinces;

    private CommuneMatcher(List<Commune> communes, List<CommuneAlias> aliases, List<Province> provinces)
    {
        _byName = communes.ToLookup(c => Key(c.Name));
        _byOldName = aliases.ToLookup(a => Key(a.OldName));
        _provinces = provinces.DistinctBy(p => ProvinceKey(p.Name)).ToDictionary(p => ProvinceKey(p.Name), p => p.Id);
    }

    public static async Task<CommuneMatcher> LoadAsync(AppDbContext db) => new(
        await db.Communes.AsNoTracking().ToListAsync(),
        await db.CommuneAliases.AsNoTracking().Include(a => a.Commune).ToListAsync(),
        await db.Provinces.AsNoTracking().ToListAsync());

    public int? ProvinceId(string? province) => _provinces.TryGetValue(ProvinceKey(province), out var id) ? id : null;

    public CommuneMatch Match(string? commune, string? province) => MatchIn(commune, ProvinceId(province));

    public CommuneMatch MatchIn(string? commune, int? provinceId)
    {
        if (string.IsNullOrWhiteSpace(commune)) return new(null, CommuneMatchKind.Empty, "Thiếu xã, phường");
        var key = Key(commune);
        var found = _byName[key].Where(c => provinceId is null || c.ProvinceId == provinceId).ToList();
        // "Phường X" và "Xã X" cùng tỉnh: người nhập ghi rõ loại thì chọn đúng loại đó
        if (found.Count > 1 && found.Where(c => c.SearchText == TextSearch.Fold(commune)).ToList() is { Count: 1 } full) found = full;
        if (found.Count == 1) return new(found[0].Id, CommuneMatchKind.Exact, null);
        if (found.Count > 1) return Ambiguous(commune);

        var old = _byOldName[key].Where(a => provinceId is null || a.Commune.ProvinceId == provinceId).DistinctBy(a => a.CommuneId).ToList();
        return old.Count switch
        {
            0 => new(null, CommuneMatchKind.NotFound, $"Không tìm thấy xã, phường \"{commune.Trim()}\""),
            1 => new(old[0].CommuneId, CommuneMatchKind.ByOldName, $"Tên cũ {Bare(old[0].OldName)}, nay là {Bare(old[0].Commune.Name)}"),
            _ => Ambiguous(commune),
        };
    }

    private static CommuneMatch Ambiguous(string commune) => new(null, CommuneMatchKind.Ambiguous, $"Có nhiều nơi tên \"{commune.Trim()}\", cần chọn");

    private static string Key(string name) => Prefix().Replace(TextSearch.Fold(name), "");
    private static string ProvinceKey(string? name) => ProvincePrefix().Replace(TextSearch.Fold(name), "");
    private static string Bare(string name) => VietnamesePrefix().Replace(name.Trim(), "");

    [GeneratedRegex(@"^((xa|phuong|thi tran|dac khu|tt) |(xa|tt|p|x)\. ?)")]
    private static partial Regex Prefix();

    [GeneratedRegex(@"^((tinh|thanh pho|tp) |(tp|t)\. ?)")]
    private static partial Regex ProvincePrefix();

    [GeneratedRegex(@"^(xã|phường|thị trấn|đặc khu) ", RegexOptions.IgnoreCase)]
    private static partial Regex VietnamesePrefix();
}
