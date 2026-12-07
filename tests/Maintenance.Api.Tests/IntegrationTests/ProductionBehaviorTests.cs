using System.Net;
using System.Net.Http.Json;
using Maintenance.Api.Tests.Infrastructure;
using Xunit;

namespace Maintenance.Api.Tests.IntegrationTests;

public sealed class ProductionBehaviorTests(ProductionApiFactory factory) : IClassFixture<ProductionApiFactory>
{
    [Fact]
    public async Task DevEndpoints_AreNotMapped()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsync("/api/dev/seed?count=1", content: null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Scalar_IsNotMapped()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/scalar/v1");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task BootstrapAdmin_CanLogin()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = ProductionApiFactory.AdminUser,
            password = ProductionApiFactory.AdminPassword,
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task DemoUsers_AreNotSeeded()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "employee",
            password = "Employee#123",
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
