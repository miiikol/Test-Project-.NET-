namespace Maintenance.Api.Security;

public static class Policies
{
    public const string EngineerOrAdmin = "EngineerOrAdmin";

    public const string AdminOnly = "AdminOnly";

    public const string LoginRateLimit = "login";
}
