namespace Maintenance.Api.Data.Entities;

public sealed class UserEntity
{
    public int Id { get; set; }

    public string Username { get; set; } = string.Empty;

    /// <summary>PBKDF2 格式：PBKDF2$迭代次数$Base64Salt$Base64Hash</summary>
    public string PasswordHash { get; set; } = string.Empty;

    public string Role { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }
}
