using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components.Authorization;

namespace ADL.Server.Authorization;

/// <summary>
/// Проверка разрешений текущего пользователя.
/// </summary>
public sealed class PermissionGate
{
    private readonly AuthenticationStateProvider _authenticationStateProvider;
    private readonly IAuthorizationService _authorizationService;

    public PermissionGate(
        AuthenticationStateProvider authenticationStateProvider,
        IAuthorizationService authorizationService)
    {
        _authenticationStateProvider = authenticationStateProvider;
        _authorizationService = authorizationService;
    }

    /// <summary>
    /// Проверяет наличие разрешения у текущего пользователя.
    /// </summary>
    public async Task<bool> IsAllowedAsync(string permissionCode)
    {
        if(!AdlPermissions.Contains(permissionCode))
            return false;

        var authState =
            await _authenticationStateProvider.GetAuthenticationStateAsync();

        if(authState.User.Identity?.IsAuthenticated != true)
            return false;

        var result = await _authorizationService.AuthorizeAsync(authState.User, permissionCode);

        return result.Succeeded;
    }
}