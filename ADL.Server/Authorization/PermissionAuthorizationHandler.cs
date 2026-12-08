using System.Security.Claims;
using ADL.Server.Services;
using Microsoft.AspNetCore.Authorization;

namespace ADL.Server.Authorization;

/// <summary>
/// Проверяет наличие разрешения у текущего пользователя.
/// Разрешения проверяются непосредственно по БД.
/// </summary>
public sealed class PermissionAuthorizationHandler
    : AuthorizationHandler<PermissionRequirement>
{
    private readonly UserService _userService;

    public PermissionAuthorizationHandler(UserService userService)
    {
        _userService = userService;
    }

    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        PermissionRequirement requirement)
    {
        var userIdValue = context.User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if(!uint.TryParse(userIdValue, out var userId))
            return;

        var hasPermission = await _userService.HasPermissionAsync(
            userId,
            requirement.PermissionCode);

        if(hasPermission)
            context.Succeed(requirement);
    }
}