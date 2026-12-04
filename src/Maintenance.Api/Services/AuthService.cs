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
    public async Task<LoginResult?> LoginAsync(string username, string password, CancellationToken ct = default)
    {
        var user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Username == username, ct);

        if (user is null || !passwordHasher.Verify(password, user.PasswordHash))
        {
            return null;
        }

        var token = tokenService.CreateToken(user);
        return new LoginResult(token.AccessToken, token.ExpiresAt, user.Username, user.Role);
    }
}
