namespace ChurchManagement.Api.Services;

public interface ICurrentUser
{
    Guid? UserId { get; }
    string? IpAddress { get; }
    bool IsInRole(string role);
}

public class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    // MapInboundClaims is false, so the JWT "sub" claim keeps its name.
    public Guid? UserId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst("sub")?.Value, out var id) ? id : null;

    public string? IpAddress => accessor.HttpContext?.Connection.RemoteIpAddress?.ToString();

    public bool IsInRole(string role) => accessor.HttpContext?.User.IsInRole(role) ?? false;
}
