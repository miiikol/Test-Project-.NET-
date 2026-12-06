using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Maintenance.Api.Data.Entities;
using Maintenance.Api.Security;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Maintenance.Api.Tests.UnitTests;

public sealed class JwtTokenServiceTests
{
    private const string SigningKey = "unit-test-signing-key-0123456789-0123456789";
    private const string Issuer = "Maintenance.Api";
    private const string Audience = "Maintenance.Api.Client";

    private static JwtTokenService CreateService(int expiryMinutes = 60) =>
        new(Options.Create(new JwtOptions
        {
            Issuer = Issuer,
            Audience = Audience,
            SigningKey = SigningKey,
            ExpiryMinutes = expiryMinutes,
        }));

    private static UserEntity CreateUser() => new()
    {
        Id = 42,
        Username = "engineer",
        Role = Roles.Engineer,
        PasswordHash = "unused",
        CreatedAt = DateTime.UtcNow,
    };

    [Fact]
    public void CreateToken_ProducesValidToken_WithExpectedIdentityAndRole()
    {
        var result = CreateService().CreateToken(CreateUser());

        var principal = new JwtSecurityTokenHandler().ValidateToken(
            result.AccessToken,
            new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = Issuer,
                ValidateAudience = true,
                ValidAudience = Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromSeconds(5),
            },
            out _);

        Assert.Equal("engineer", principal.Identity!.Name);
        Assert.True(principal.IsInRole(Roles.Engineer));
        Assert.Equal("42", principal.FindFirst(ClaimTypes.NameIdentifier)!.Value);
    }

    [Fact]
    public void CreateToken_UsesConfiguredExpiry()
    {
        var before = DateTime.UtcNow;

        var result = CreateService(expiryMinutes: 15).CreateToken(CreateUser());

        var after = DateTime.UtcNow;
        var lowerBound = before.AddMinutes(15).AddSeconds(-5);
        var upperBound = after.AddMinutes(15).AddSeconds(5);

        Assert.InRange(result.ExpiresAt, lowerBound, upperBound);
    }
}
