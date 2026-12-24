using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Identity;

namespace FieldSalesDms.Web.Services;

/// <summary>
/// Chính sách mật khẩu BR-210: tối thiểu 8 ký tự (đặt ở IdentityOptions), cho phép cụm từ có dấu cách,
/// chặn mật khẩu phổ biến và mật khẩu chứa số điện thoại. Không bắt chữ hoa, số, ký tự đặc biệt.
/// </summary>
public class PasswordRules : IPasswordValidator<AppUser>
{
    private static readonly HashSet<string> Common = new(StringComparer.OrdinalIgnoreCase)
    {
        "12345678", "123456789", "1234567890", "87654321", "11111111", "00000000", "88888888", "66668888",
        "12341234", "123123123", "password", "password1", "matkhau", "matkhau1", "matkhau123", "qwertyui",
        "qwerty123", "abc12345", "abcd1234", "iloveyou", "fieldsales123", "fieldsales2026", "thuocla123", "admin123",
    };

    public Task<IdentityResult> ValidateAsync(UserManager<AppUser> manager, AppUser user, string? password)
    {
        var p = (password ?? "").Trim();
        var squashed = p.Replace(" ", "");
        var errors = new List<IdentityError>();

        if (Common.Contains(squashed))
            errors.Add(new IdentityError { Code = "Common", Description = "Mật khẩu này quá phổ biến, dễ bị đoán. Hãy chọn một cụm từ khác." });

        var phone = PhoneNumber.Normalize(user.UserName);
        if (phone is not null && (squashed.Contains(phone) || squashed.Contains(phone[1..])))
            errors.Add(new IdentityError { Code = "Phone", Description = "Mật khẩu không được chứa số điện thoại." });

        return Task.FromResult(errors.Count == 0 ? IdentityResult.Success : IdentityResult.Failed([.. errors]));
    }
}

/// <summary>Thông báo lỗi Identity bằng tiếng Việt.</summary>
public class VietnameseIdentityErrors : IdentityErrorDescriber
{
    public override IdentityError PasswordTooShort(int length) => new() { Code = nameof(PasswordTooShort), Description = $"Mật khẩu cần ít nhất {length} ký tự." };
    public override IdentityError PasswordMismatch() => new() { Code = nameof(PasswordMismatch), Description = "Mật khẩu hiện tại không đúng." };
    public override IdentityError DuplicateUserName(string userName) => new() { Code = nameof(DuplicateUserName), Description = "Số điện thoại này đã có tài khoản." };
    public override IdentityError InvalidUserName(string? userName) => new() { Code = nameof(InvalidUserName), Description = "Số điện thoại không hợp lệ." };
    public override IdentityError DefaultError() => new() { Code = nameof(DefaultError), Description = "Có lỗi, hãy thử lại." };
}
