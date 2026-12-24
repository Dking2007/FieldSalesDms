using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Ai xem được điểm KPI, hồ sơ, hành trình chuyên viên (BR-118, 126, 213). Theo quyền từng việc, không theo tên vai trò; phạm vi phân hiệu
/// (ScopeService) áp bên trên quyền. Quyền cấp riêng có hạn (UserPermission.ExpiresOn) đã được PermissionService tính vào UserScope.Perms.
/// Không có quyền đọc nhận xét: phần mềm không ghi nhận xét đánh giá (BR-220).
/// Trang không đủ quyền thì Forbid(); handler htmx/JSON của trang cũng gọi đúng hàm này.
/// </summary>
public class KpiAccess(ScopeService scope)
{
    /// <summary>Điểm KPI, xếp loại: quyền kpi.view (mặc định chỉ Trưởng phòng). Chuyên viên không bao giờ thấy điểm (BR-118).</summary>
    public bool CanViewScores(UserScope s) => !s.IsRep && s.Can(Perm.KpiView);

    /// <summary>Điểm của một chuyên viên cụ thể: có quyền và người đó trong phạm vi.</summary>
    public async Task<bool> CanViewScoresAsync(UserScope s, Guid repId) => CanViewScores(s) && await scope.CanSeeRepAsync(s, repId);

    /// <summary>Trọng số, mục tiêu chung, ngưỡng KPI: quyền kpi.manage (mặc định chỉ Trưởng phòng).</summary>
    public bool CanEditKpiSettings(UserScope s) => !s.IsRep && s.Can(Perm.KpiManage);

    /// <summary>Bản đồ trực tiếp: quyền map.live (Tổng hợp chỉ khi được cấp riêng có hạn, BR-213).</summary>
    public bool CanViewLiveMap(UserScope s) => !s.IsRep && s.Can(Perm.MapLive);

    /// <summary>Hành trình, lịch tháng, địa điểm của chuyên viên: quyền travel.view và người đó trong phạm vi (BR-126).</summary>
    public async Task<bool> CanViewTravelAsync(UserScope s, Guid repId) => !s.IsRep && s.Can(Perm.TravelView) && await scope.CanSeeRepAsync(s, repId);

    /// <summary>Hồ sơ chuyên viên (A23): xem được điểm hoặc hành trình của người đó (screens.md mục C: Tổng hợp không có, trừ khi được cấp quyền).</summary>
    public async Task<bool> CanViewRepProfileAsync(UserScope s, Guid repId) =>
        !s.IsRep && (s.Can(Perm.KpiView) || s.Can(Perm.TravelView)) && await scope.CanSeeRepAsync(s, repId);
}
