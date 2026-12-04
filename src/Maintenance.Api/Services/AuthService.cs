using Maintenance.Api.Data;
using Maintenance.Api.Models;
using Maintenance.Api.Security;
using Microsoft.EntityFrameworkCore;

namespace Maintenance.Api.Services;

public sealed class AuthService(
    AppDbContext db,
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
            .FirstOrDefaultAsync(u => u.Username == username, ct);

        if (user is null)
        {
            // 用户不存在时也执行一次等价哈希校验，避免通过响应耗时枚举账号。
            passwordHasher.Verify(password, DummyPasswordHash.Value);
            return null;
        }

        if (!passwordHasher.Verify(password, user.PasswordHash))
        {
            return null;
        }

        var token = tokenService.CreateToken(user);
        return new LoginResult(token.AccessToken, token.ExpiresAt, user.Username, user.Role);
    }
}
