using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Phiếu đơn được tính vào số liệu (KPI, báo cáo, dashboard): đã vào sổ (Saved), chưa hủy. Phiếu không xóa cứng (BR-56)
/// nên "đã xóa" chính là đã hủy. Một chỗ duy nhất để mọi con số cùng bỏ một loại phiếu.
/// </summary>
public static class SalesQuery
{
    public static IQueryable<Visit> ValidVisits(IQueryable<Visit> q) => q.Where(v => !v.IsCancelled && v.Status == VisitStatus.Saved);

    public static IQueryable<VisitLine> ValidLines(AppDbContext db) =>
        db.VisitLines.Where(l => !l.Visit.IsCancelled && l.Visit.Status == VisitStatus.Saved && l.Visit.Result == VisitResult.Sold);
}
