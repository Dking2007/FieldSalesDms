using FieldSalesDms.Web.Domain;
using FieldSalesDms.Tests.M4;

namespace FieldSalesDms.Tests.M5;

/// <summary>
/// Dữ liệu cho test M5. Dùng lại builder của M4 (M4Data) và M1 (TestData); ở đây chỉ thêm phần M5 cần.
/// Test có thông báo bắt buộc luôn gửi cho phân hiệu mới (NewBranchAsync) để không chặn chuyên viên của test khác (cả bộ test dùng chung một CSDL).
/// </summary>
public static class M5Data
{
    /// <summary>Phiếu đơn ghi thẳng vào CSDL lúc 10:00 giờ Việt Nam của ngày businessDate. Không có dòng hàng = Không bán.</summary>
    public static Task<int> AddVisitAsync(this AppFixture app, int outletId, Guid repId, DateOnly businessDate, params (int ProductId, int Qty)[] lines) =>
        app.InsertVisitAsync(repId, outletId, lines: lines, visitedAtUtc: businessDate.ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc));

    public static Task<int> AddCancelledVisitAsync(this AppFixture app, int outletId, Guid repId, DateOnly businessDate, params (int ProductId, int Qty)[] lines) =>
        app.InsertVisitAsync(repId, outletId, lines: lines, visitedAtUtc: businessDate.ToDateTime(new TimeOnly(3, 0), DateTimeKind.Utc), cancelled: true);

    /// <summary>Ngày Nghỉ trong kế hoạch tuần của chuyên viên.</summary>
    public static Task AddOffDayAsync(this AppFixture app, Guid repId, DateOnly date) => app.PlanAsync(repId, date, [], [], PlanDayType.Off);
}

public static class M5Notices
{
    /// <summary>Thông báo ghi thẳng vào CSDL. Mặc định: đã đăng 1 ngày trước, hết hạn sau 7 ngày (theo đồng hồ của test), không bắt buộc xác nhận.</summary>
    public static async Task<int> NewAnnouncementAsync(this AppFixture app, string title, int[]? branchIds = null, bool requireAck = false,
        AnnouncementStatus status = AnnouncementStatus.Published, DateTime? publishedAtUtc = null, DateTime? expiresAtUtc = null,
        AnnouncementType type = AnnouncementType.CompanyNews, int? productId = null, string body = "Nội dung thông báo thử.")
    {
        var now = app.Clock.UtcNow;
        var a = new Announcement
        {
            Title = title, Body = body, Type = type, ProductId = productId, RequireAck = requireAck, Status = status,
            PublishedAtUtc = status == AnnouncementStatus.Published ? publishedAtUtc ?? now.AddDays(-1) : null, ExpiresAtUtc = expiresAtUtc ?? now.AddDays(7),
        };
        foreach (var b in branchIds ?? []) a.Branches.Add(new AnnouncementBranch { BranchId = b });
        return await app.Db(async db =>
        {
            db.Announcements.Add(a);
            await db.SaveChangesAsync();
            return a.Id;
        });
    }
}
