using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using ChurchManagement.Api.Helpers;
using ChurchManagement.Api.Models.Entities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace ChurchManagement.Api.Services;

public record AccessToken(string Token, DateTime ExpiresAtUtc);

public interface ITokenService
{
    AccessToken CreateAccessToken(ApplicationUser user, IEnumerable<string> roles, IEnumerable<string>? permissions = null);

    // A new random refresh token (raw value, shown to the client once)
    string GenerateRefreshToken();

    // SHA-256 hex of a refresh token. This is what the database stores
    string Hash(string token);
}

public class TokenService(IOptions<JwtOptions> options, TimeProvider time) : ITokenService
{
    private readonly JwtOptions _jwt = options.Value;
    private readonly JsonWebTokenHandler _handler = new();

    public AccessToken CreateAccessToken(ApplicationUser user, IEnumerable<string> roles, IEnumerable<string>? permissions = null)
    {
        var now = time.GetUtcNow().UtcDateTime;
        var expires = now.AddMinutes(_jwt.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new("sub", user.Id.ToString()),
            new("email", user.Email ?? string.Empty),
            new("name", user.FullName),
            new("jti", Guid.NewGuid().ToString())
        };
        // The church this account belongs to. The platform account has none.
        if (user.TenantId is { } tenantId) claims.Add(new Claim("tid", tenantId.ToString()));
        claims.AddRange(roles.Select(r => new Claim("role", r)));
        // What the account may do (from its church role). Changes reach the token the next time it is refreshed.
        // "pv" marks a token that carries abilities, so an account with none is not mistaken for an older token
        if (permissions is not null)
        {
            claims.Add(new Claim("pv", "1"));
            claims.AddRange(permissions.Select(p => new Claim("perm", p)));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwt.SigningKey));
        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = _jwt.Issuer,
            Audience = _jwt.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expires,
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256)
        };

        return new AccessToken(_handler.CreateToken(descriptor), expires);
    }

    public string GenerateRefreshToken() =>
        Convert.ToBase64String(RandomNumberGenerator.GetBytes(64))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');

    public string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();
}
