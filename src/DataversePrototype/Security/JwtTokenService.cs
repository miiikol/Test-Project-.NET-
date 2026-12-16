using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using DataversePrototype.Data;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace DataversePrototype.Security;

/// <summary>复用 Maintenance.Api 的 JWT 签发思路：sub/NameIdentifier 放用户 Guid，Role 放角色，EmployeeNo 作登录名。</summary>
public sealed class JwtTokenService(IOptions<JwtOptions> options)
{
    public TokenResult CreateToken(MntUser user)
    {
        var jwt = options.Value;
        var now = DateTime.UtcNow;
        var expiresAt = now.AddMinutes(jwt.ExpiryMinutes);

        var claims = new[]
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new Claim(JwtRegisteredClaimNames.UniqueName, user.EmployeeNo),
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.EmployeeNo),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
            new Claim("employeeNo", user.EmployeeNo),
            new Claim("name", user.Name),
            new Claim("department", user.Department),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
        };

        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: jwt.Issuer,
            audience: jwt.Audience,
            claims: claims,
            notBefore: now,
            expires: expiresAt,
            signingCredentials: credentials);

        return new TokenResult(new JwtSecurityTokenHandler().WriteToken(token), expiresAt);
    }
}

public sealed record TokenResult(string AccessToken, DateTime ExpiresAt);
