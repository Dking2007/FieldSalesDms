using System.Security.Claims;
using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

namespace FieldSalesDms.Web.Services;

/// <summary>Thêm họ tên và cờ "phải đổi mật khẩu" vào phiên đăng nhập.</summary>
public class AppClaimsFactory(UserManager<AppUser> users, RoleManager<IdentityRole<Guid>> roles, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AppUser, IdentityRole<Guid>>(users, roles, options)
{
    public const string MustChange = "must_change_password";

    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var id = await base.GenerateClaimsAsync(user);
        id.AddClaim(new Claim("full_name", user.FullName));
        if (user.MustChangePassword) id.AddClaim(new Claim(MustChange, "1"));
        if (user.TwoFactorEnabled) id.AddClaim(new Claim(TwoFactorService.Claim, "1"));
        return id;
    }
}
