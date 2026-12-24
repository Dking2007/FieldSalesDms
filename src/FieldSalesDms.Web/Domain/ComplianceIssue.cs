namespace FieldSalesDms.Web.Domain;

/// <summary>
/// Loại hồ sơ thiếu (BR-70). Tám giá trị đầu là C1..C8 trong tài liệu; SignedReportMissing (C9) chỉ bật khi RequireSignedMonthlyReport (BR-151).
/// Mã chỉ dùng trong code; giao diện hiện tên ở ComplianceText.Label (glossary.md mục 3).
/// </summary>
public enum ComplianceIssue
{
    MissingPhoto,
    LocationUnexplained,
    ReceiptPending,
    DayNotClosed,
    PlanNotSubmitted,
    OutletIncomplete,
    StockCountMissing,
    SettlementOpen,
    SignedReportMissing,
}

/// <summary>Đỏ = thiếu (chuyên viên phải bổ sung), vàng = cần xem lại.</summary>
public enum ComplianceSeverity { Missing, Review }
