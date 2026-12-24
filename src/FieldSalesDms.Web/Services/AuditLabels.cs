using System.Globalization;
using System.Text.Json;
using FieldSalesDms.Web.Domain;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Đổi một dòng nhật ký thành câu tiếng Việt. Cột chưa có nhãn ở đây thì không hiện, để không lộ tên cột trong mã.
/// Thêm entity IAudited mới thì thêm tên và nhãn cột vào đây.
/// </summary>
public static class AuditLabels
{
    private static readonly CultureInfo Vi = CultureInfo.GetCultureInfo("vi-VN");

    private static readonly Dictionary<string, string> Entities = new()
    {
        [nameof(Setting)] = "Cấu hình",
        ["RolePermission"] = "Quyền của vai trò",
        [nameof(UserPermission)] = "Quyền cấp riêng",
        [nameof(AppUser)] = "Tài khoản",
        [nameof(Branch)] = "Phân hiệu",
        [nameof(SalesArea)] = "Khu vực bán hàng",
        [nameof(SalesAreaAssignment)] = "Phân công khu vực",
        [nameof(CustomFieldDefinition)] = "Câu hỏi thêm",
        [nameof(Product)] = "Sản phẩm",
        [nameof(Outlet)] = "Điểm bán",
        [nameof(Distributor)] = "Nhà phân phối",
        [nameof(DistributorWarehouse)] = "Kho nhà phân phối",
        [nameof(DistributorShipment)] = "Phiếu công ty xuất",
        [nameof(DistributorShipmentLine)] = "Số bao trên phiếu công ty xuất",
        [nameof(DistributorSalesReport)] = "Báo cáo bán ra",
        [nameof(DistributorSalesReportLine)] = "Số bao trên báo cáo bán ra",
        [nameof(DistributorOpeningStock)] = "Tồn đầu nhà phân phối",
        [nameof(NoSaleReason)] = "Lý do không bán",
        [nameof(QuickNote)] = "Ghi chú nhanh",
        [nameof(KpiDefinition)] = "Trọng số KPI",
        [nameof(KpiTarget)] = "Mục tiêu KPI riêng của chuyên viên",
        [nameof(KpiResult)] = "Kết quả KPI",
        [nameof(KpiMonthlyScore)] = "Điểm KPI tháng",
        [nameof(Visit)] = "Phiếu đơn",
        [nameof(VisitLine)] = "Dòng hàng phiếu đơn",
        [nameof(StockReceipt)] = "Phiếu nhận hàng",
        [nameof(StockReceiptLine)] = "Dòng hàng phiếu nhận",
        [nameof(DayClose)] = "Chốt ngày",
        [nameof(StockAdjustment)] = "Điều chỉnh tồn",
        [nameof(StockAdjustmentLine)] = "Dòng điều chỉnh tồn",
        [nameof(StockCount)] = "Kiểm kê",
        [nameof(StockCountLine)] = "Dòng kiểm kê",
        [nameof(SupplementRequest)] = "Yêu cầu bổ sung",
        [nameof(MonthClose)] = "Chốt sổ tháng",
        [nameof(MonthlySettlement)] = "Đối chiếu tháng",
        [nameof(MonthlySettlementLine)] = "Dòng đối chiếu tháng",
        [nameof(SignedReport)] = "Báo cáo có dấu",
        [nameof(WeeklyPlan)] = "Kế hoạch tuần",
        [nameof(PlanDay)] = "Ngày trong kế hoạch",
        [nameof(PlanDayCommune)] = "Xã trong kế hoạch",
        [nameof(PlanDayOutlet)] = "Điểm bán trong kế hoạch",
        [nameof(OutletChangeRequest)] = "Đề xuất sửa điểm bán",
        [nameof(MonthSession)] = "Phiên tháng",
        [nameof(SessionDirective)] = "Hướng xử lý phiên tháng",
        [nameof(MonthlyMarketNote)] = "Ghi chú thị trường tháng",
        [nameof(Announcement)] = "Thông báo",
        [nameof(ReportTemplate)] = "Mẫu báo cáo",
        [nameof(ArchiveAccess)] = "Kho lưu trữ",
        ["ArchivePackage"] = "Gói lưu trữ",
        ["ArchiveVault"] = "Kho lưu trữ",
        [PeriodBundleBuilder.Entity] = "Bộ hồ sơ kỳ",
        [PhotoService.LimitError] = "Giới hạn ảnh trong ngày",
        ["UserSession"] = "Máy đang đăng nhập",
    };

    /// <summary>Nhóm hiện ở cột "Loại" và bộ lọc của A14. Entity không có ở đây thuộc nhóm Chứng từ.</summary>
    private static readonly Dictionary<AuditGroup, string[]> GroupEntities = new()
    {
        [AuditGroup.Catalog] = [nameof(Branch), nameof(SalesArea), nameof(SalesAreaAssignment), nameof(CustomFieldDefinition), nameof(Product), nameof(Distributor),
            nameof(DistributorWarehouse), nameof(NoSaleReason), nameof(QuickNote), nameof(Announcement), nameof(ReportTemplate)],
        [AuditGroup.Setting] = [nameof(Setting), "RolePermission", nameof(UserPermission)],
        [AuditGroup.Kpi] = [nameof(KpiDefinition), nameof(KpiTarget), nameof(KpiResult), nameof(KpiMonthlyScore)],
        [AuditGroup.Outlet] = [nameof(Outlet), nameof(OutletChangeRequest)],
        [AuditGroup.Archive] = [nameof(ArchiveAccess), "ArchivePackage", "ArchiveVault"],
        [AuditGroup.Account] = [nameof(AppUser), "UserSession"],
    };

    public static string GroupLabel(AuditGroup g) => g switch
    {
        AuditGroup.Document => "Chứng từ",
        AuditGroup.Catalog => "Danh mục",
        AuditGroup.Setting => "Cấu hình và quyền",
        AuditGroup.Kpi => "KPI",
        AuditGroup.Outlet => "Điểm bán",
        AuditGroup.Archive => "Kho lưu trữ",
        AuditGroup.Account => "Tài khoản",
        _ => "",
    };

    public static AuditGroup GroupOf(string entity)
    {
        foreach (var (g, list) in GroupEntities) if (list.Contains(entity)) return g;
        return AuditGroup.Document;
    }

    /// <summary>Tên entity thuộc nhóm (trừ Chứng từ — nhóm còn lại).</summary>
    public static IReadOnlyList<string> EntitiesOf(AuditGroup g) => GroupEntities.TryGetValue(g, out var e) ? e : [];

    /// <summary>Tên entity của mọi nhóm có danh sách riêng, để lọc nhóm Chứng từ bằng "không thuộc nhóm nào khác".</summary>
    public static IReadOnlyList<string> AllGrouped => GroupEntities.Values.SelectMany(x => x).ToList();

    private static readonly Dictionary<string, string> Fields = new()
    {
        ["Value"] = "Giá trị",
        ["Weight"] = "Trọng số",
        ["DefaultTarget"] = "Mục tiêu chung",
        ["Target"] = "Mục tiêu",
        ["FullName"] = "Họ tên",
        ["PhoneNumber"] = "Số điện thoại",
        ["UserRole"] = "Vai trò",
        ["Branches"] = "Phân hiệu",
        ["Name"] = "Tên",
        ["Code"] = "Mã",
        ["ShortName"] = "Tên trên báo cáo",
        ["Aliases"] = "Tên gọi khác",
        ["Unit"] = "Đơn vị",
        ["PackSize"] = "Số bao một cây",
        ["Price"] = "Giá",
        ["ShowInReportAlways"] = "Luôn có trong báo cáo",
        ["LaunchDate"] = "Ngày ra mắt",
        ["Description"] = "Mô tả",
        ["SellingPoints"] = "Điểm nổi bật",
        ["Status"] = "Trạng thái",
        ["OwnerName"] = "Chủ",
        ["Phone"] = "Điện thoại",
        ["SecondaryPhone"] = "Điện thoại khác",
        ["Address"] = "Địa chỉ",
        ["ContactName"] = "Người liên hệ",
        ["LicenseNo"] = "Số giấy phép",
        ["LicenseExpiresOn"] = "Giấy phép đến",
        ["Note"] = "Ghi chú",
        ["AsOf"] = "Ngày kiểm",
        ["ShippedOn"] = "Ngày xuất",
        ["CompanyDocNo"] = "Số phiếu",
        ["ReceivedOn"] = "Ngày nhận báo cáo",
        ["IsDeleted"] = "Đã xóa",
        ["Quantity"] = "Số bao",
        ["Type"] = "Loại",
        ["Latitude"] = "Vĩ độ",
        ["Longitude"] = "Kinh độ",
        ["RetailLicenseNo"] = "Số giấy phép",
        ["RetailLicenseExpiry"] = "Giấy phép đến",
        ["AssignedRepId"] = "Chuyên viên",
        ["IsVerified"] = "Đã xác minh",
        ["LifecycleStage"] = "Giai đoạn",
        ["Text"] = "Nội dung",
        ["Label"] = "Câu hỏi",
        ["FieldType"] = "Cách trả lời",
        ["Options"] = "Các lựa chọn",
        ["IsRequired"] = "Bắt buộc",
        ["IsActive"] = "Đang dùng",
        ["SortOrder"] = "Thứ tự",
        ["RequiresNote"] = "Bắt buộc ghi chú",
        ["Communes"] = "Xã, phường",
        ["RepId"] = "Chuyên viên",
        ["Role"] = "Phụ trách",
        ["FromDate"] = "Từ ngày",
        ["ToDate"] = "Đến ngày",
        ["Permission"] = "Việc",
        ["Granted"] = "Cấp thêm",
        ["ExpiresOn"] = "Đến hết ngày",
        ["CheckCode"] = "Loại hồ sơ thiếu",
        ["Subject"] = "Chứng từ",
        ["Message"] = "Lời nhắn",
        ["DueDate"] = "Hạn",
        ["Title"] = "Tiêu đề",
        ["Body"] = "Nội dung",
        ["Definition"] = "Nội dung mẫu",
        ["Success"] = "Thành công",
        ["Reason"] = "Lý do",
        ["Result"] = "Kết quả",
        ["Amount"] = "Thành tiền",
        ["BusinessDate"] = "Ngày",
        ["DeviceLabel"] = "Máy",
        ["TwoFactorEnabled"] = "Xác thực hai lớp",
        ["RevokedAtUtc"] = "Đăng xuất lúc",
    };

    /// <summary>Cột lưu bằng enum, chữ hiện lấy ở Labels. Cùng tên cột mà khác entity thì ghi "Entity.Cột".</summary>
    private static readonly Dictionary<string, Type> Enums = new()
    {
        ["AppUser.Status"] = typeof(AccountStatus),
        ["SalesAreaAssignment.Role"] = typeof(AreaRole),
        ["CustomFieldDefinition.FieldType"] = typeof(CustomFieldType),
        ["Distributor.Status"] = typeof(DistributorStatus),
        ["Outlet.Type"] = typeof(OutletType),
        ["Outlet.LifecycleStage"] = typeof(LifecycleStage),
        ["Product.Status"] = typeof(ProductStatus),
    };

    /// <summary>Cột enum có chữ hiện ở nơi khác Labels.</summary>
    private static readonly Dictionary<string, Func<string, string?>> EnumText = new()
    {
        ["SupplementRequest.CheckCode"] = s => Enum.TryParse<ComplianceIssue>(s, out var c) ? ComplianceText.Label(c) : null,
        ["ArchiveAccess.Kind"] = s => s switch
        {
            "CreateVault" => "Tạo kho", "Seal" => "Niêm phong", "Open" => "Mở gói", "Download" => "Tải về",
            "ChangePassword" => "Đổi mật khẩu", "FailedAttempt" => "Nhập sai mật khẩu", "Recover" => "Khôi phục bằng khóa", _ => null,
        },
    };

    /// <summary>Mọi tên giá trị enum của Domain: giá trị chưa có chữ tiếng Việt thì không hiện mã.</summary>
    private static readonly HashSet<string> EnumNames = typeof(AuditLog).Assembly.GetTypes()
        .Where(t => t.IsEnum && t.Namespace?.StartsWith("FieldSalesDms.Web.Domain") == true).SelectMany(Enum.GetNames).ToHashSet();

    public static string Entity(string entity) => Entities.GetValueOrDefault(entity, "Chứng từ khác");

    /// <summary>users: họ tên theo Id, để cột trỏ tới người dùng hiện tên.</summary>
    public static string Describe(AuditLog log, IReadOnlyDictionary<Guid, string> users)
    {
        var old = Parse(log.OldValues);
        var now = Parse(log.NewValues);
        if (log.Entity == "RolePermission")
            return string.Join("; ", now.GroupBy(x => x.Value.ValueKind == JsonValueKind.True)
                .Select(g => (g.Key ? "Bật: " : "Tắt: ") + string.Join(", ", g.Select(x => Perm.Label(x.Key)))));

        string Show(string field, JsonElement v) =>
            v.ValueKind == JsonValueKind.String && v.TryGetGuid(out var id) ? users.GetValueOrDefault(id, Empty) : Value(log.Entity, field, v);
        string Full(Dictionary<string, JsonElement> row) =>
            string.Join("; ", row.Where(x => Fields.ContainsKey(x.Key)).Select(x => (x.Key, Text: Show(x.Key, x.Value))).Where(x => x.Text != Empty).Select(x => $"{Fields[x.Key]}: {x.Text}"));

        if (log.Action == AuditAction.Insert) return "Tạo mới. " + Full(now);
        if (log.Action == AuditAction.Delete) return "Xóa. " + Full(old);
        var changes = now.Where(x => Fields.ContainsKey(x.Key))
            .Select(x => $"{Fields[x.Key]}: {(old.TryGetValue(x.Key, out var o) ? Show(x.Key, o) : Empty)} → {Show(x.Key, x.Value)}").ToList();
        return changes.Count == 0 ? "Sửa thông tin" : string.Join("; ", changes);
    }

    /// <summary>Cột Trường · Cũ · Mới của A14. Thêm mới, xóa: Trường trống, giá trị ở Mới hoặc Cũ. Cột chưa có nhãn thì chỉ đếm.</summary>
    public static (string Field, string? Old, string? New) Change(AuditLog log, IReadOnlyDictionary<Guid, string> users)
    {
        if (log.Entity == "RolePermission") return ("Việc", null, Describe(log, users));
        if (log.Action == AuditAction.Insert) return ("", null, Describe(log, users).Replace("Tạo mới. ", "").Trim());
        if (log.Action == AuditAction.Delete) return ("", Describe(log, users).Replace("Xóa. ", "").Trim(), null);
        var old = Parse(log.OldValues);
        var now = Parse(log.NewValues);
        string Show(string field, JsonElement v) =>
            v.ValueKind == JsonValueKind.String && v.TryGetGuid(out var id) ? users.GetValueOrDefault(id, Empty) : Value(log.Entity, field, v);
        var known = now.Where(x => Fields.ContainsKey(x.Key)).ToList();
        if (known.Count == 0) return (now.Count == 0 ? "" : $"Sửa {now.Count} trường", null, null);
        return (string.Join(", ", known.Select(x => Fields[x.Key])),
            string.Join("; ", known.Select(x => old.TryGetValue(x.Key, out var o) ? Show(x.Key, o) : Empty)),
            string.Join("; ", known.Select(x => Show(x.Key, x.Value))));
    }

    public static string Verb(AuditAction a) => a switch { AuditAction.Insert => "Tạo", AuditAction.Delete => "Xóa", _ => "Sửa" };

    private const string Empty = "trống";

    private static string Value(string entity, string field, JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.True => "Có",
        JsonValueKind.False => "Không",
        JsonValueKind.Number => v.GetDecimal().ToString("#,0.######", Vi),
        JsonValueKind.String when v.GetString() is { Length: > 0 } s =>
            field == "Permission" ? Perm.Label(s)
            : field == "UserRole" ? AppRoles.Display(s)
            : Enums.TryGetValue($"{entity}.{field}", out var type) && Enum.TryParse(type, s, out var e) ? Labels.Of((Enum)e!)
            : EnumText.TryGetValue($"{entity}.{field}", out var f) && f(s) is { Length: > 0 } t ? t
            : EnumNames.Contains(s) ? "đã đổi"
            : entity == nameof(Setting) && s is "true" or "false" ? (s == "true" ? "Có" : "Không")
            : (DateOnly.TryParseExact(s, "yyyy-MM-dd", out var d) ? d.ToString("dd/MM/yyyy") : s),
        JsonValueKind.Array when v.GetArrayLength() > 0 => string.Join(", ", v.EnumerateArray().Select(x => x.ToString())),
        _ => Empty,
    };

    private static Dictionary<string, JsonElement> Parse(string? json) =>
        json is null ? [] : JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json) ?? [];
}

/// <summary>Nhóm của dòng nhật ký trên A14 (bộ lọc "Loại").</summary>
public enum AuditGroup { Document, Catalog, Setting, Kpi, Outlet, Archive, Account }
