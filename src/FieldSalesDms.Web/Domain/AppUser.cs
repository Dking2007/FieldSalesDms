using Microsoft.AspNetCore.Identity;

namespace FieldSalesDms.Web.Domain;

/// <summary>Người dùng. UserName là số điện thoại đã chuẩn hóa (chỉ chữ số, bắt đầu bằng 0).</summary>
public class AppUser : IdentityUser<Guid>
{
    public string FullName { get; set; } = "";

    /// <summary>Bắt đổi mật khẩu ở lần đăng nhập tới: tài khoản mới hoặc vừa được cấp lại (BR-210).</summary>
    public bool MustChangePassword { get; set; } = true;

    /// <summary>Văn phòng cấp tài khoản, chưa bàn giao máy thì chưa lập phiếu thật được (BR-209).</summary>
    public AccountStatus Status { get; set; } = AccountStatus.PendingHandover;

    /// <summary>Phân hiệu của chuyên viên. Giám sát dùng SupervisorBranch.</summary>
    public int? BranchId { get; set; }
    public Branch? Branch { get; set; }

    /// <summary>Ngày vào làm và ngày nghỉ.</summary>
    public DateOnly? StartDate { get; set; }
    public DateOnly? EndDate { get; set; }

    /// <summary>Lần mở phần mềm gần nhất, cập nhật mỗi phút một lần khi đang dùng.</summary>
    public DateTime? LastSeenAtUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Phiên bản màn giải thích vị trí đã bấm "Tôi đã hiểu" (BR-208), so với cấu hình LocationNoticeVersion.</summary>
    public string? LocationNoticeAckVersion { get; set; }
    public DateTime? LocationNoticeAckAtUtc { get; set; }
}

public enum AccountStatus
{
    PendingHandover = 0,
    Active = 1,
    Locked = 2,
    /// <summary>Đang bàn giao để nghỉ (BR-147).</summary>
    Offboarding = 3,
    /// <summary>Đã nghỉ, không đăng nhập được.</summary>
    Left = 4,
}
