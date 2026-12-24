using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace FieldSalesDms.Tests.M8;

/// <summary>
/// security.md "thư viện JS ghim bản, commit kèm, SRI": thư viện nằm trong wwwroot/lib (libman.json), phục vụ từ chính máy chủ;
/// mã băm SHA-384 ghim trong src/FieldSalesDms.Web/lib-integrity.txt (scripts/sri.sh). Không trang nào tải script, CSS từ máy khác.
/// </summary>
public partial class SriTests
{
    private static string Web()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "FieldSalesDms.sln"))) d = d.Parent;
        return Path.Combine(d?.FullName ?? throw new InvalidOperationException("Không thấy thư mục gốc repo"), "src", "FieldSalesDms.Web");
    }

    [Fact]
    public void Sri_lib_files_match_pinned_hashes()
    {
        var lib = Path.Combine(Web(), "wwwroot", "lib");
        var pinned = File.ReadAllLines(Path.Combine(Web(), "lib-integrity.txt")).Where(l => l.Length > 0)
            .Select(l => l.Split("  ", 2)).ToDictionary(p => p[1], p => p[0]);
        var files = Directory.EnumerateFiles(lib, "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".js") || f.EndsWith(".css"))
            .Select(f => Path.GetRelativePath(lib, f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(files, pinned.Keys.Order(StringComparer.Ordinal).ToList()); // thêm/bớt thư viện thì chạy lại scripts/sri.sh
        foreach (var f in files)
            Assert.True(pinned[f] == "sha384-" + Convert.ToBase64String(SHA384.HashData(File.ReadAllBytes(Path.Combine(lib, f)))),
                $"{f} khác bản đã ghim; tải lại đúng phiên bản trong libman.json hoặc chạy scripts/sri.sh nếu cố ý nâng cấp");
    }

    [GeneratedRegex("""<(?:script|link)\b[^>]*\b(?:src|href)\s*=\s*["'](?:https?:)?//""", RegexOptions.IgnoreCase)]
    private static partial Regex ExternalAsset();

    [Fact]
    public void Security_pages_load_scripts_and_styles_only_from_own_server()
    {
        var hits = Directory.EnumerateFiles(Path.Combine(Web(), "Pages"), "*.cshtml", SearchOption.AllDirectories)
            .SelectMany(f => ExternalAsset().Matches(File.ReadAllText(f)).Select(m => $"{Path.GetFileName(f)}: {m.Value}"))
            .ToList();
        Assert.Empty(hits);
    }
}
