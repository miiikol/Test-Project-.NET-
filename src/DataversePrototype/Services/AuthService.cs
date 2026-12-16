using DataversePrototype.Data;
using DataversePrototype.Security;
using Microsoft.EntityFrameworkCore;

namespace DataversePrototype.Services;

/// <summary>复用 Maintenance.Api AuthService：EmployeeNo 作为登录名，PBKDF2 校验，失败也做等价哈希避免账号枚举。</summary>
public sealed class AuthService(
    DataverseDbContext db,
    IPasswordHasher passwordHasher,
    JwtTokenService tokenService)
{
    private static readonly IPasswordHasher DummyHasher = new Pbkdf2PasswordHasher();
    private static readonly Lazy<string> DummyPasswordHash =
        new(() => DummyHasher.Hash("dummy-password-for-timing"));

    public async Task<LoginResult?> LoginAsync(string username, string password, CancellationToken ct = default)
    {
        var user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.EmployeeNo == username, ct);

        if (user is null)
        {
            // 用户不存在时也执行一次等价哈希校验，避免通过响应耗时枚举账号。
            passwordHasher.Verify(password, DummyPasswordHash.Value);
            return null;
        }

        if (string.IsNullOrEmpty(user.PasswordHash) || !passwordHasher.Verify(password, user.PasswordHash))
        {
            return null;
        }

        var token = tokenService.CreateToken(user);
        return new LoginResult(token.AccessToken, token.ExpiresAt, user);
    }
}

public sealed record LoginResult(string AccessToken, DateTime ExpiresAt, MntUser User);
