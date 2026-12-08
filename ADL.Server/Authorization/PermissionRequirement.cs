using Microsoft.AspNetCore.Authorization;

namespace ADL.Server.Authorization;

/// <summary>
/// Требование наличия конкретного разрешения.
/// </summary>
public sealed record PermissionRequirement(string PermissionCode)
    : IAuthorizationRequirement;