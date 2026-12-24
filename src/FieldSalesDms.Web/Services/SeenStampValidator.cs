using FieldSalesDms.Web.Data;
using FieldSalesDms.Web.Domain;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FieldSalesDms.Web.Services;

/// <summary>Nhân lúc kiểm phiên (mỗi phút một lần, BR-203) ghi luôn lần dùng cuối, khỏi ghi ở mỗi lượt bấm.</summary>
public class SeenStampValidator(IOptions<SecurityStampValidatorOptions> options, SignInManager<AppUser> signIn, ILoggerFactory log, AppDbContext db, IClock clock)
    : SecurityStampValidator<AppUser>(options, signIn, log)
{
    protected override async Task SecurityStampVerified(AppUser user, CookieValidatePrincipalContext context)
    {
        await base.SecurityStampVerified(user, context);
        var now = clock.UtcNow;
        await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(x => x.SetProperty(u => u.LastSeenAtUtc, now));
    }
}
