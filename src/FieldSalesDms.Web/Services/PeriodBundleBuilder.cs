using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Gói zip của một kỳ (A29): Excel tổng hợp (tháng đã chốt lấy đúng file lúc chốt), hai mẫu giấy và đối chiếu tháng của từng chuyên viên, ảnh bản có dấu,
/// danh sách ảnh check-in, nhật ký sửa đổi của kỳ, manifest.json (tên tệp, SHA-256, số byte). Mỗi lần tải ghi nhật ký (ai, kỳ).
/// Chỉ người thấy mọi phân hiệu và có quyền mở kho lưu trữ (Tổng hợp, Trưởng phòng). M7b dùng lại để niêm phong gói.
/// </summary>
public class PeriodBundleBuilder(AppDbContext db, PeriodArchiveService archive, ReportService reports, MonthSummaryService summaries, UploadService uploads,
    SettingService settings, IClock clock)
{
    public const string Entity = "PeriodBundle";

    public static bool CanDownload(UserScope s) => !s.IsRep && s.BranchIds is null && s.Can(Perm.ArchiveOpen);

    public static string FileName(PeriodKey key, string? branchName) =>
        $"LuuTru_{key}_{(string.IsNullOrWhiteSpace(branchName) ? "ToanPhong" : new string(branchName.Where(char.IsLetterOrDigit).ToArray()))}.zip";

    public async Task BuildAsync(UserScope s, PeriodKey key, int? branchId, Stream output, CancellationToken ct = default)
    {
        var count = await WriteZipAsync(s, key, branchId, output, ct);
        db.AuditLogs.Add(new AuditLog { AtUtc = clock.UtcNow, UserId = s.UserId, Entity = Entity, Key = key + (branchId is { } b ? $"/{b}" : ""), Action = AuditAction.Insert,
            Reason = $"Tải gói lưu trữ {key.Label} ({count} tệp)" });
        await db.SaveChangesAsync(ct);
    }

    /// <summary>Ghi zip của kỳ vào output, không ghi nhật ký (niêm phong ghi nhật ký riêng). Trả số tệp, không kể manifest.json.</summary>
    public async Task<int> WriteZipAsync(UserScope s, PeriodKey key, int? branchId, Stream output, CancellationToken ct = default)
    {
        if (!CanDownload(s)) throw new ForbiddenException("Chỉ Tổng hợp và Trưởng phòng tải được gói lưu trữ.");
        var files = new List<(string Name, byte[] Bytes)>();
        var company = await settings.GetAsync("CompanyName") ?? ExcelExportService.CompanyName;
        var view = await archive.GetPeriodAsync(s, key, branchId, null, 1, 100_000, ct);
        var repIds = view.Rows.Select(r => r.RepId).ToList();
        var phones = await db.Users.AsNoTracking().Where(u => repIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.PhoneNumber ?? u.Id.ToString("N")[..8], ct);
        var (salesT, listT) = (await reports.GetTemplateAsync("MonthlySales", ct), await reports.GetTemplateAsync("CustomerList", ct));

        foreach (var (y, m) in key.Months)
        {
            var mk = $"{y:0000}-{m:00}";
            var close = await db.MonthCloses.AsNoTracking().FirstOrDefaultAsync(c => c.Year == y && c.Month == m && c.Status == MonthCloseStatus.Closed, ct);
            if (close?.ExcelPath is { } p && branchId is null && uploads.ResolvePrivate(p) is { } path)
                files.Add(($"TongHop_{mk}_v{close.Version}.xlsx", await File.ReadAllBytesAsync(path, ct)));
            else if (new DateOnly(y, m, 1) <= clock.BusinessDate(clock.UtcNow))
                files.Add(($"TongHop_{mk}.xlsx", ExcelExportService.MonthSummary(await summaries.GetMonthSummaryAsync(s, y, m, branchId, ct), company)));

            foreach (var rep in repIds)
            {
                var code = phones.GetValueOrDefault(rep, rep.ToString("N")[..8]);
                if (await reports.GetMonthlySalesReportAsync(s, rep, y, m, ct) is { Days.Count: > 0 } sales)
                    files.Add(($"{code}/BaoCaoBanHang_{code}_{mk}.xlsx", ExcelExportService.MonthlySales(sales, salesT)));
                if (await reports.GetCustomerListAsync(s, rep, y, m, ct) is { } list && list.Rows.Any(r => r.CareCount > 0))
                    files.Add(($"{code}/DanhSachKhachHang_{code}_{mk}.xlsx", ExcelExportService.CustomerList(list, listT)));
                var st = await db.MonthlySettlements.AsNoTracking().Include(x => x.Rep).ThenInclude(r => r.Branch).Include(x => x.Lines).ThenInclude(l => l.Product)
                    .FirstOrDefaultAsync(x => x.RepId == rep && x.Year == y && x.Month == m, ct);
                if (st is not null)
                    files.Add(($"{code}/DoiChieu_{code}_{mk}.xlsx", ExcelExportService.Settlement(st, st.Rep.FullName, st.Rep.Branch?.Name ?? "", company)));
                foreach (var sr in await db.SignedReports.AsNoTracking().Where(x => x.RepId == rep && x.Year == y && x.Month == m && !x.IsDeleted).ToListAsync(ct))
                    if (uploads.ResolvePrivate(sr.ScanPath) is { } scan)
                        files.Add(($"{code}/BanCoDau_{(sr.Kind == SignedReportKind.MonthlySales ? "BaoCaoBanHang" : "DanhSachKhachHang")}_{code}_{mk}{Path.GetExtension(scan)}",
                            await File.ReadAllBytesAsync(scan, ct)));
            }
        }
        files.Add(($"AnhCheckIn_{key}.xlsx", await PhotosAsync(key, repIds, ct)));
        files.Add(($"NhatKy_{key}.xlsx", await AuditAsync(key, ct)));

        var manifest = new
        {
            Period = key.ToString(), Label = key.Label, BranchId = branchId, GeneratedAtUtc = clock.UtcNow, GeneratedBy = s.UserId,
            Files = files.Select(f => new { File = f.Name, Sha256 = Convert.ToHexStringLower(SHA256.HashData(f.Bytes)), Bytes = f.Bytes.Length }).ToList(),
        };
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, bytes) in files)
            {
                await using var e = await zip.CreateEntry(name, CompressionLevel.Optimal).OpenAsync(ct);
                await e.WriteAsync(bytes, ct);
            }
            await using var me = await zip.CreateEntry("manifest.json").OpenAsync(ct);
            await JsonSerializer.SerializeAsync(me, manifest, new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }, ct);
        }
        return files.Count;
    }

    private async Task<byte[]> PhotosAsync(PeriodKey key, List<Guid> reps, CancellationToken ct)
    {
        var (from, to) = key.Range;
        var rows = await SalesQuery.ValidVisits(db.Visits).AsNoTracking().Where(v => reps.Contains(v.RepId) && v.BusinessDate >= from && v.BusinessDate <= to && v.PhotoId != null)
            .Join(db.Photos, v => v.PhotoId, p => p.Id, (v, p) => new { v.Id, v.VisitedAtUtc, Outlet = v.Outlet.Name, Rep = v.Rep.FullName, p.RelativePath, p.Hash })
            .OrderBy(x => x.VisitedAtUtc).ToListAsync(ct);
        using var book = ExcelStyle.NewBook();
        var sheet = book.AddWorksheet("Ảnh check-in");
        string[] h = ["Phiếu đơn", "Giờ", "Chuyên viên", "Điểm bán", "Đường dẫn ảnh", "Mã băm ảnh"];
        for (var c = 0; c < h.Length; c++) sheet.Cell(1, c + 1).SetValue(h[c]);
        var row = 1;
        foreach (var r in rows)
        {
            row++;
            sheet.Cell(row, 1).SetValue(r.Id);
            sheet.Cell(row, 2).SetValue(clock.ToLocal(r.VisitedAtUtc));
            sheet.Cell(row, 2).Style.DateFormat.Format = "dd/MM/yyyy HH:mm";
            sheet.Cell(row, 3).SetValue(ExcelSafe.Text(r.Rep));
            sheet.Cell(row, 4).SetValue(ExcelSafe.Text(r.Outlet));
            sheet.Cell(row, 5).SetValue(r.RelativePath);
            ExcelSafe.Put(sheet.Cell(row, 6), r.Hash?.ToString("X16", System.Globalization.CultureInfo.InvariantCulture) ?? "");
        }
        ExcelStyle.Table(sheet, 1, h.Length);
        return ExcelStyle.Bytes(book);
    }

    private async Task<byte[]> AuditAsync(PeriodKey key, CancellationToken ct)
    {
        var (from, to) = key.Range;
        var (startUtc, endUtc) = (clock.StartOfDayUtc(from), clock.StartOfDayUtc(to.AddDays(1)));
        var rows = await db.AuditLogs.AsNoTracking().Where(a => a.AtUtc >= startUtc && a.AtUtc < endUtc && a.Entity != Entity).OrderBy(a => a.Id).Take(50_000)
            .Select(a => new { a.AtUtc, User = db.Users.Where(u => u.Id == a.UserId).Select(u => u.FullName).FirstOrDefault(), a.Entity, a.Key, a.Action, a.Reason }).ToListAsync(ct);
        using var book = ExcelStyle.NewBook();
        var sheet = book.AddWorksheet("Nhật ký sửa đổi");
        string[] h = ["Lúc", "Người sửa", "Loại chứng từ", "Chứng từ", "Thao tác", "Lý do"];
        for (var c = 0; c < h.Length; c++) sheet.Cell(1, c + 1).SetValue(h[c]);
        var row = 1;
        foreach (var r in rows)
        {
            row++;
            sheet.Cell(row, 1).SetValue(clock.ToLocal(r.AtUtc));
            sheet.Cell(row, 1).Style.DateFormat.Format = "dd/MM/yyyy HH:mm";
            sheet.Cell(row, 2).SetValue(ExcelSafe.Text(r.User ?? "Hệ thống"));
            sheet.Cell(row, 3).SetValue(r.Entity);
            ExcelSafe.Put(sheet.Cell(row, 4), r.Key);
            sheet.Cell(row, 5).SetValue(r.Action switch { AuditAction.Insert => "Thêm", AuditAction.Update => "Sửa", _ => "Xóa" });
            sheet.Cell(row, 6).SetValue(ExcelSafe.Text(r.Reason ?? ""));
        }
        ExcelStyle.Table(sheet, 1, h.Length);
        return ExcelStyle.Bytes(book);
    }
}
