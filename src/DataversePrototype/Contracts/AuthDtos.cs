namespace DataversePrototype.Contracts;

/// <summary>登录请求：Username 使用种子账号的 EmployeeNo（employee / engineer / admin）。</summary>
public sealed record LoginRequest(string Username, string Password);

public sealed record LoginUser(string EmployeeNo, string Name, string Role, string Department);

public sealed record LoginResponse(string AccessToken, string TokenType, DateTime ExpiresAt, LoginUser User);
