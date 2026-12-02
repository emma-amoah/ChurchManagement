using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models;

namespace ChurchManagement.Api.Services;

public interface ICurrentUser
{
    Guid? UserId { get; }
    string? IpAddress { get; }
    bool IsInRole(string role);

    // Whether the role of the signed-in person allows this (see Permissions). Without the real token, the standard abilities of the built-in roles.
    bool HasPermission(string permission) =>
        Roles.All.Any(r => IsInRole(r) && Permissions.DefaultsFor(r).Contains(permission));
}

public class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    // MapInboundClaims is false, so the JWT "sub" claim keeps its name.
    public Guid? UserId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst("sub")?.Value, out var id) ? id : null;

    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public bool IsInRole(string role) => accessor.HttpContext?.User.IsInRole(role) ?? false;

    public bool HasPermission(string permission) =>
        accessor.HttpContext?.User is { } user && PermissionCheck.Has(user, permission);
}
