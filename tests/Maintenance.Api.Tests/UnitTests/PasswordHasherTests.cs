using Maintenance.Api.Security;
using Xunit;

namespace Maintenance.Api.Tests.UnitTests;

public sealed class PasswordHasherTests
{
    private readonly Pbkdf2PasswordHasher _hasher = new();

    [Fact]
    public void Hash_UsesPbkdf2Format()
    {
        var hash = _hasher.Hash("Employee#123");

        var parts = hash.Split('$');
        Assert.Equal(4, parts.Length);
        Assert.Equal("PBKDF2", parts[0]);
        Assert.True(int.Parse(parts[1]) >= 100_000);
        Assert.NotEmpty(parts[2]);
        Assert.NotEmpty(parts[3]);
    }

    [Fact]
    public void Verify_CorrectPassword_ReturnsTrue()
    {
        var hash = _hasher.Hash("Engineer#123");

        Assert.True(_hasher.Verify("Engineer#123", hash));
    }

    [Fact]
    public void Verify_WrongPassword_ReturnsFalse()
    {
        var hash = _hasher.Hash("Admin#123");

        Assert.False(_hasher.Verify("admin#123", hash));
    }

    [Fact]
    public void Hash_UsesRandomSalt_AndRejectsTamperedHash()
    {
        var first = _hasher.Hash("SamePassword#1");
        var second = _hasher.Hash("SamePassword#1");

        Assert.NotEqual(first, second);

        var tampered = first[..^2] + (first[^2] == 'A' ? 'B' : 'A') + first[^1];
        Assert.False(_hasher.Verify("SamePassword#1", tampered));
    }
}
