using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace FieldSalesDms.Web.Services.Import;

/// <summary>Đọc file, cho xem và sửa từng dòng, rồi mới ghi (BR-152, BR-184). Lô chỉ người tải lên mở được.</summary>
public class ImportService(AppDbContext db, IEnumerable<IRowImporter> importers, IAuditContext audit, IClock clock)
{
    public IRowImporter For(ImportKind kind) => importers.Single(i => i.Kind == kind);

    /// <summary>Đọc và kiểm, chưa ghi vào danh mục nào. Trả mã lô.</summary>
    public async Task<ServiceResult<int>> PreviewAsync(UserScope s, ImportKind kind, Stream file, string fileName, Dictionary<string, string>? options = null)
    {
        s.EnsureCanEditCatalog();
        var importer = For(kind);
        SheetTable table;
        try { table = ExcelSheetReader.Read(file, importer.Fields); }
        catch (ImportFileException e) { return ServiceResult<int>.Fail(e.Message); }

        var name = Path.GetFileName(fileName);
        var batch = new ImportBatch
        {
            Kind = kind, FileName = name.Length > 200 ? name[..200] : name, CreatedById = s.UserId, CreatedAtUtc = clock.UtcNow, Options = options ?? [], Rows = table.Rows,
        };
        if (importer.HasProductColumns)
        {
            var matcher = new ProductMatcher(await db.Products.AsNoTracking().ToListAsync());
            batch.Columns = table.OtherHeaders.Select(matcher.Match).ToList();
        }
        await CheckAsync(s, importer, batch);
        db.ImportBatches.Add(batch);
        await db.SaveChangesAsync();
        return ServiceResult<int>.Success(batch.Id);
    }

    public async Task<ImportBatch?> FindAsync(UserScope s, int id)
    {
        s.EnsureCanEditCatalog();
        return await db.ImportBatches.SingleOrDefaultAsync(b => b.Id == id && b.CreatedById == s.UserId);
    }

    /// <summary>Sửa ô của một dòng rồi kiểm lại. Chỉ đổi các trường có trong values.</summary>
    public Task<string?> EditRowAsync(UserScope s, int id, int no, IReadOnlyDictionary<string, string?> values) => ChangeAsync(s, id, batch =>
    {
        if (batch.Rows.SingleOrDefault(r => r.No == no) is not { } row) return "Không tìm thấy dòng này.";
        foreach (var (k, v) in values)
            if (string.IsNullOrWhiteSpace(v)) row.Raw.Remove(k); else row.Raw[k] = v.Trim();
        return null;
    });

    public Task<string?> SetActionAsync(UserScope s, int id, int no, ImportRowAction action) => ChangeAsync(s, id, batch =>
    {
        if (batch.Rows.SingleOrDefault(r => r.No == no) is not { } row) return "Không tìm thấy dòng này.";
        if (action == ImportRowAction.Create && !For(batch.Kind).CanCreateDuplicate) return "Dòng trùng ở đây chỉ gộp hoặc bỏ qua được.";
        row.Action = action;
        return null;
    });

    /// <summary>Cột là sản phẩm nào; null là bỏ cột này.</summary>
    public async Task<string?> ConfirmColumnsAsync(UserScope s, int id, IReadOnlyDictionary<string, int?> products)
    {
        var known = await db.Products.Select(p => p.Id).ToListAsync();
        return await ChangeAsync(s, id, batch =>
        {
            foreach (var c in batch.Columns.Where(c => products.ContainsKey(c.Header)))
                (c.ProductId, c.Confirmed) = (products[c.Header] is { } p && known.Contains(p) ? p : null, true);
            var twice = batch.Columns.Where(c => c.Confirmed && c.ProductId is not null).GroupBy(c => c.ProductId).FirstOrDefault(g => g.Count() > 1);
            return twice is null ? null : $"Hai cột \"{string.Join("\" và \"", twice.Select(c => c.Header))}\" đang cùng một sản phẩm.";
        });
    }

    public async Task<ServiceResult<int>> CommitAsync(UserScope s, int id)
    {
        if (await FindAsync(s, id) is not { } batch) return ServiceResult<int>.Fail("Không tìm thấy lô này.");
        await using var tx = await db.Database.BeginTransactionAsync();
        // Giữ chỗ trước khi ghi: bấm hai lần thì lần sau chờ rồi thấy lô đã nhập
        var now = clock.UtcNow;
        if (await db.ImportBatches.Where(b => b.Id == id && b.CommittedAtUtc == null).ExecuteUpdateAsync(x => x.SetProperty(b => b.CommittedAtUtc, now)) == 0)
            return ServiceResult<int>.Fail("Lô này đã nhập rồi.");
        if (batch.Columns.Any(c => !c.Confirmed)) return ServiceResult<int>.Fail("Xác nhận các cột sản phẩm trước.");

        // Danh mục có thể đã đổi từ lúc xem trước
        var importer = For(batch.Kind);
        await CheckAsync(s, importer, batch);
        var rows = batch.Rows.Where(r => r.Writable).ToList();
        if (rows.Count == 0) return ServiceResult<int>.Fail("Không có dòng nào nhập được.");
        audit.Reason = "Nạp từ file " + batch.FileName;
        try { batch.CommittedCount = await importer.CommitAsync(s, batch, rows); }
        catch (ImportFileException e)
        {
            await tx.RollbackAsync();
            db.ChangeTracker.Clear();
            return ServiceResult<int>.Fail(e.Message);
        }
        batch.CommittedAtUtc = now;
        db.Entry(batch).Property(b => b.Rows).IsModified = true;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult<int>.Success(batch.CommittedCount);
    }

    private async Task<string?> ChangeAsync(UserScope s, int id, Func<ImportBatch, string?> change)
    {
        if (await FindAsync(s, id) is not { } batch) return "Không tìm thấy lô này.";
        if (batch.CommittedAtUtc is not null) return "Lô này đã nhập rồi.";
        if (change(batch) is { } error)
        {
            db.ChangeTracker.Clear(); // bỏ thay đổi dở dang để lần đọc sau lấy lại từ CSDL
            return error;
        }
        await CheckAsync(s, For(batch.Kind), batch);
        db.Entry(batch).Property(b => b.Rows).IsModified = true;
        db.Entry(batch).Property(b => b.Columns).IsModified = true;
        await db.SaveChangesAsync();
        return null;
    }

    private static async Task CheckAsync(UserScope s, IRowImporter importer, ImportBatch batch)
    {
        foreach (var r in batch.Rows) (r.Values, r.Ids, r.Status, r.Messages) = (new(r.Raw), [], ImportRowStatus.Ok, []);
        foreach (var r in batch.Rows)
            foreach (var c in batch.Columns.Where(c => c is { Confirmed: true, ProductId: not null }))
                if (ExcelSheetReader.Whole(r.Get(c.Header)) is -1) r.Review($"{c.Header}: \"{r.Get(c.Header)}\" không phải số bao");
        await importer.CheckAsync(s, batch);
    }

    /// <summary>Số bao từng sản phẩm của một dòng, bỏ ô trống và số 0.</summary>
    public static List<(int ProductId, int Quantity)> Quantities(ImportBatch batch, ImportRow row) =>
        batch.Columns.Where(c => c is { Confirmed: true, ProductId: not null }).Select(c => (Id: c.ProductId!.Value, Quantity: ExcelSheetReader.Whole(row.Get(c.Header)) ?? 0)).Where(x => x.Quantity > 0).ToList();
}
