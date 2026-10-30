using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Microsoft.IdentityModel.Tokens;

namespace TicketFlow.Infrastructure.Security;

public sealed record JwtSettings(string Issuer, string Audience, byte[] SigningKey)
{
    public static JwtSettings Create(string signingKey, string issuer = "ticketflow", string audience = "ticketflow-api")
    {
        var bytes = Convert.FromBase64String(signingKey);
        if (bytes.Length < 32) throw new InvalidOperationException("Jwt:SigningKey must contain at least 32 random bytes, encoded as base64.");
        return new JwtSettings(issuer, audience, bytes);
    }

    public TokenValidationParameters Validation() => new()
    {
        ValidateIssuer = true,
        ValidIssuer = Issuer,
        ValidateAudience = true,
        ValidAudience = Audience,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(SigningKey),
        ValidateLifetime = true,
        RequireExpirationTime = true,
        RequireSignedTokens = true,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        ClockSkew = TimeSpan.FromSeconds(5),
        NameClaimType = "sub",
        RoleClaimType = "role",
    };
}

public sealed record AccessToken(string Token, DateTimeOffset ExpiresAt);

public sealed class JwtTokens(JwtSettings settings, TimeProvider clock)
{
    public AccessToken Issue(Guid userId, string role)
    {
        var now = clock.GetUtcNow();
        var expires = now.AddMinutes(5);
        var token = new JwtSecurityToken(settings.Issuer, settings.Audience,
            [new Claim("sub", userId.ToString("D")), new Claim("role", role), new Claim("jti", Guid.NewGuid().ToString("N"))],
            now.UtcDateTime, expires.UtcDateTime, new SigningCredentials(new SymmetricSecurityKey(settings.SigningKey), SecurityAlgorithms.HmacSha256));
        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}
