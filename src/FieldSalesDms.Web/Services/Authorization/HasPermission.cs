using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace FieldSalesDms.Web.Services.Authorization;

/// <summary>Trang chỉ mở được khi người dùng có quyền này (BR-213), ví dụ [HasPermission(Perm.CatalogView)].</summary>
public sealed class HasPermissionAttribute(string perm) : AuthorizeAttribute(PermissionPolicyProvider.Prefix + perm);

public sealed record PermissionRequirement(string Perm) : IAuthorizationRequirement;

/// <summary>Dựng chính sách cho tên "perm:…" khi cần, khỏi khai báo từng quyền trong Program.cs.</summary>
public sealed class PermissionPolicyProvider(IOptions<AuthorizationOptions> options) : DefaultAuthorizationPolicyProvider(options)
{
    public const string Prefix = "perm:";

    public override Task<AuthorizationPolicy?> GetPolicyAsync(string policyName) => policyName.StartsWith(Prefix)
        ? Task.FromResult<AuthorizationPolicy?>(new AuthorizationPolicyBuilder().RequireAuthenticatedUser()
            .AddRequirements(new PermissionRequirement(policyName[Prefix.Length..])).Build())
        : base.GetPolicyAsync(policyName);
}

public sealed class PermissionHandler(PermissionService perms) : AuthorizationHandler<PermissionRequirement>
{
    protected override async Task HandleRequirementAsync(AuthorizationHandlerContext context, PermissionRequirement requirement)
    {
        if (await perms.HasAsync(context.User, requirement.Perm)) context.Succeed(requirement);
    }
}
