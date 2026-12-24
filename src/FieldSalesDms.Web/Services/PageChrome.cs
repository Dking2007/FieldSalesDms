namespace FieldSalesDms.Web.Services;

/// <summary>
/// Khóa ViewData cho phần đầu trang văn phòng (_AdminLayout): đường dẫn, menu con, bộ chọn kỳ.
/// Trang gán <c>ViewData[PageChrome.Crumbs] = new List&lt;(string Title, string? Href)&gt; {…}</c> (model của _Breadcrumb),
/// <c>ViewData[PageChrome.SubNav]</c> = <c>IReadOnlyList&lt;NavMenu.Item&gt;</c> (model của _SubNav), <c>ViewData[PageChrome.Period]</c> = <see cref="Services.Period"/>.
/// </summary>
public static class PageChrome
{
    public const string Crumbs = "Crumbs", SubNav = "SubNav", Period = "Period";
    /// <summary>Nút bên phải tiêu đề: <c>IReadOnlyList&lt;(string Title, string Icon, string Href)&gt;</c>.</summary>
    public const string Actions = "Actions";
}
