using System.Net;
using System.Net.Http.Json;
using Maintenance.Api.Graph;
using Maintenance.Api.Models;
using Maintenance.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Maintenance.Api.Tests.IntegrationTests;

public sealed class TicketNotificationTests
{
    [Fact]
    public void DefaultRegistration_UsesNoOpNotification()
    {
        using var factory = new ApiFactory();

        var notifications = factory.Services.GetRequiredService<IGraphNotificationService>();

        Assert.IsType<NoOpGraphNotificationService>(notifications);
    }

    [Fact]
    public async Task NotificationFailure_DoesNotBreakTicketCreation()
    {
        using var factory = new ThrowingNotificationFactory();
        using var client = await factory.CreateClientAsAsync("employee", "Employee#123");

        var response = await client.PostAsJsonAsync("/api/tickets", new
        {
            title = "通知失败也不影响创建",
            device = "测试设备",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var ticket = await response.Content.ReadFromJsonAsync<Ticket>();
        Assert.NotNull(ticket);
        Assert.True(ticket!.Id > 0);
    }

    private sealed class ThrowingNotificationFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IGraphNotificationService>();
                services.AddSingleton<IGraphNotificationService, ThrowingNotificationService>();
            });
        }
    }

    private sealed class ThrowingNotificationService : IGraphNotificationService
    {
        public Task NotifyTicketCreatedAsync(Ticket ticket, CancellationToken ct = default) =>
            throw new InvalidOperationException("模拟 Graph 通知故障");
    }
}
