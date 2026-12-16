using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using DataversePrototype.Services;

namespace DataversePrototype.Api;

/// <summary>从已校验的 JWT claims 取得用户 Guid（替换原 X-Demo-User 演示头）；服务层仍按 actorId 执行规则。</summary>
public static class CurrentUser
{
    public static Guid GetUserId(HttpContext http)
    {
        var raw = http.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? http.User.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (Guid.TryParse(raw, out var id))
        {
            return id;
        }

        throw new TicketRuleException(TicketRuleError.Forbidden, "访问令牌缺少有效的用户身份标识");
    }
}
