using Xunit;

namespace GraphDemo.Tests;

public sealed class GraphDemoOptionsTests
{
    private static readonly IReadOnlyDictionary<string, string?> EmptyEnvironment =
        new Dictionary<string, string?>();

    [Fact]
    public void Parse_Defaults_ToDelegatedWithUserRead()
    {
        var options = GraphDemoOptions.Parse([], EmptyEnvironment);

        Assert.Equal(GraphDemoOptions.DelegatedMode, options.Mode);
        Assert.Equal(new[] { "User.Read" }, options.Scopes);
        Assert.False(options.ShowHelp);
    }

    [Fact]
    public void Parse_Application_UsesDefaultScope()
    {
        var options = GraphDemoOptions.Parse(
            ["--mode", "application"],
            EmptyEnvironment);

        Assert.Equal(GraphDemoOptions.ApplicationMode, options.Mode);
        Assert.Equal(new[] { "https://graph.microsoft.com/.default" }, options.Scopes);
    }

    [Fact]
    public void TryValidate_RequiresTenantAndClient()
    {
        var options = GraphDemoOptions.Parse([], EmptyEnvironment);

        Assert.False(options.TryValidate(out var error));
        Assert.Contains("TenantId", error);
    }

    [Fact]
    public void TryValidate_ApplicationRequiresSecret()
    {
        var options = GraphDemoOptions.Parse(
            ["--mode", "application", "--tenant-id", "tenant", "--client-id", "client"],
            EmptyEnvironment);

        Assert.False(options.TryValidate(out var error));
        Assert.Contains("ClientSecret", error);
    }

    [Fact]
    public void TryValidate_RejectsUnknownMode()
    {
        var options = GraphDemoOptions.Parse(
            ["--mode", "unknown", "--tenant-id", "tenant", "--client-id", "client"],
            EmptyEnvironment);

        Assert.False(options.TryValidate(out var error));
        Assert.Contains("不支持的 mode", error);
    }

    [Fact]
    public void Parse_Help_SkipsValidation()
    {
        var options = GraphDemoOptions.Parse(["--help"], EmptyEnvironment);

        Assert.True(options.ShowHelp);
        Assert.True(options.TryValidate(out _));
    }

    [Fact]
    public void Parse_ReadsEnvironmentValues()
    {
        var environment = new Dictionary<string, string?>
        {
            ["GraphDemo__Mode"] = "application",
            ["GraphDemo__TenantId"] = "tenant-from-env",
            ["GraphDemo__ClientId"] = "client-from-env",
            ["GraphDemo__ClientSecret"] = "secret-from-env",
            ["GraphDemo__Scopes"] = "User.Read.All,Mail.Read",
        };

        var options = GraphDemoOptions.Parse([], environment);

        Assert.Equal(GraphDemoOptions.ApplicationMode, options.Mode);
        Assert.Equal("tenant-from-env", options.TenantId);
        Assert.Equal("client-from-env", options.ClientId);
        Assert.Equal("secret-from-env", options.ClientSecret);
        Assert.Equal(new[] { "User.Read.All", "Mail.Read" }, options.Scopes);
        Assert.True(options.TryValidate(out _));
    }
}
