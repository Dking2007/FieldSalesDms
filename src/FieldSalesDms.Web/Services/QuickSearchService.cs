using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>Một dòng kết quả tìm nhanh: chữ chính, dòng phụ, đường dẫn, biểu tượng.</summary>
public sealed record QuickHit(string Title, string Detail, string Href, string Icon);

/// <summary>Một nhóm kết quả (Điểm bán, Chuyên viên, Nhà phân phối, Phiếu nhận, Màn hình).</summary>
public sealed record QuickGroup(string Title, IReadOnlyList<QuickHit> Hits);

/// <summary>
/// Ô tìm nhanh ở thanh trên (Ctrl K, navigation.md mục Báo cáo): chỉ đọc lại những gì người dùng đã được xem.
/// Điểm bán, chuyên viên, nhà phân phối, phiếu nhận đều đi qua ScopeService; màn hình lấy từ menu của vai trò đó.
/// Không dấu, như ô tìm điểm bán (BR-92).
/// </summary>
public class QuickSearchService(AppDbContext db, ScopeService scope)
{
    public const int PerGroup = 5;
    /// <summary>Gõ ít hơn 2 chữ thì chỉ gợi ý màn hình, chưa tìm dữ liệu.</summary>
    public const int MinLength = 2;

    public async Task<IReadOnlyList<QuickGroup>> SearchAsync(UserScope s, string? query, IReadOnlyList<NavMenu.Item> menu)
    {
        var folded = TextSearch.Fold(query);
        var tokens = TextSearch.Tokens(query);
        var groups = new List<QuickGroup>();
        if (tokens.Sum(t => t.Length) < MinLength)
        {
            groups.Add(new("Màn hình", Screens(menu, "").Take(6).ToList()));
            return groups;
        }

        if (s.Can(Perm.CatalogView))
        {
            var q = scope.Outlets(s).AsNoTracking();
            foreach (var t in tokens) q = q.Where(o => o.SearchText.Contains(t));
            var rows = await q.OrderBy(o => o.Name).ThenBy(o => o.Id).Take(PerGroup)
                .Select(o => new { o.Id, o.Name, o.LifecycleStage, Commune = o.Commune.Name }).ToListAsync();
            groups.Add(new("Điểm bán", rows.Select(o => new QuickHit(o.Name, $"{o.Commune} · {Labels.Of(o.LifecycleStage)}", $"/admin/diem-ban/{o.Id}", "store")).ToList()));
        }

        // Chỉ vai trò mở được hồ sơ chuyên viên (BR-53). Vài chục người: gập dấu trong bộ nhớ, tìm được cả số điện thoại
        if (s.Can(Perm.KpiView) || s.Can(Perm.TravelView))
        {
            var reps = await scope.Reps(s).AsNoTracking().OrderBy(u => u.FullName).Select(u => new { u.Id, u.FullName, u.UserName, Branch = u.Branch == null ? "" : u.Branch.Name }).ToListAsync();
            groups.Add(new("Chuyên viên", reps.Where(r => Matches($"{r.FullName} {r.UserName}", tokens)).Take(PerGroup)
                .Select(r => new QuickHit(r.FullName, $"{r.Branch} · {PhoneNumber.Format(r.UserName ?? "")}".Trim(' ', '·'), $"/admin/doi-ngu/{r.Id}", "user")).ToList()));
        }

        if (s.Can(Perm.CatalogView))
        {
            var ds = await scope.Distributors(s).AsNoTracking().OrderBy(d => d.Name).Select(d => new { d.Id, d.Name, d.Phone, Province = d.Province.Name }).ToListAsync();
            groups.Add(new("Nhà phân phối", ds.Where(d => Matches($"{d.Name} {d.Phone}", tokens)).Take(PerGroup)
                .Select(d => new QuickHit(d.Name, d.Province, $"/admin/distributors/{d.Id}", "truck")).ToList()));
        }

        if ((s.Can(Perm.ReceiptsCheck) || s.Can(Perm.ReportsView)) && query?.Trim() is { Length: >= 2 } no)
        {
            var rs = await scope.ByRep(s, db.StockReceipts).AsNoTracking().Where(r => !r.IsDeleted && r.DocumentNo != null && r.DocumentNo.Contains(no))
                .OrderByDescending(r => r.ReceivedAtUtc).Take(PerGroup)
                .Select(r => new { r.Id, r.DocumentNo, r.BusinessDate, Rep = r.Rep.FullName, Distributor = r.Distributor.Name }).ToListAsync();
            groups.Add(new("Phiếu nhận", rs.Select(r => new QuickHit($"Phiếu {r.DocumentNo}", $"{r.Rep} nhận ở {r.Distributor}, {r.BusinessDate:dd/MM/yyyy}", $"/admin/duyet-phieu-nhan?id={r.Id}", "receipt")).ToList()));
        }

        groups.Add(new("Màn hình", Screens(menu, folded).Take(4).ToList()));
        return groups.Where(g => g.Hits.Count > 0).ToList();
    }

    private static bool Matches(string text, IReadOnlyList<string> tokens)
    {
        var f = TextSearch.Fold(text);
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        return tokens.All(t => f.Contains(t) || (t.All(char.IsAsciiDigit) && digits.Contains(t)));
    }

    private static IEnumerable<QuickHit> Screens(IReadOnlyList<NavMenu.Item> menu, string folded) =>
        menu.Where(i => folded.Length == 0 || TextSearch.Fold(i.Title + " " + i.Intro).Contains(folded))
            .Select(i => new QuickHit(i.Title, i.Intro, i.Href, "layers"));
}
