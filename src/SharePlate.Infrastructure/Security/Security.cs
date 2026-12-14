using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SharePlate.Application.Abstractions;
using SharePlate.Domain.Entities;

namespace SharePlate.Infrastructure.Security;

public sealed class JwtOptions
{
    public const string Section = "Jwt";
    public string Issuer { get; set; } = "SharePlate";
    public string Audience { get; set; } = "SharePlate.Clients";
    /// <summary>At least 32 characters. Set via environment variable Jwt__Key, never commit it.</summary>
    public string Key { get; set; } = "";
    public int ExpiryHours { get; set; } = 12;
}

/// <summary>Adapter over ASP.NET Core Identity's PBKDF2 password hasher.</summary>
public sealed class IdentityPasswordHasher : IPasswordHasher
{
    private readonly PasswordHasher<AppUser> _inner = new();

    public string Hash(string password) => _inner.HashPassword(null!, password);

    public bool Verify(string hash, string password) =>
        !string.IsNullOrEmpty(hash) &&
        _inner.VerifyHashedPassword(null!, hash, password) != PasswordVerificationResult.Failed;
}

/// <summary>Creates signed JWTs with sub, name, email and role claims.</summary>
public sealed class JwtTokenService(IOptions<JwtOptions> options, IClock clock) : ITokenService
{
    public (string Token, DateTime ExpiresAt) CreateToken(AppUser user)
    {
        var o = options.Value;
        if (o.Key.Length < 32) throw new InvalidOperationException("Jwt:Key must be at least 32 characters.");

        var expires = clock.UtcNow.AddHours(o.ExpiryHours);
        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim("name", user.FullName),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim("role", user.Role.ToString())
        };
        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(o.Key)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(o.Issuer, o.Audience, claims, clock.UtcNow, expires, credentials);
        return (new JwtSecurityTokenHandler().WriteToken(token), expires);
    }
}
