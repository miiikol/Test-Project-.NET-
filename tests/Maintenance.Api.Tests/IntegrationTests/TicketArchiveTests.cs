using System.Net;
using System.Net.Http.Json;
using Maintenance.Api.Models;
using Maintenance.Api.SharePoint;
using Maintenance.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace Maintenance.Api.Tests.IntegrationTests;

public sealed class TicketArchiveTests
{
    [Fact]
    public void DefaultRegistration_UsesNoOpArchive()
    {
        using var factory = new ApiFactory();

        Assert.IsType<NoOpSharePointArchiveService>(
            factory.Services.GetRequiredService<ISharePointArchiveService>());
    }

    [Fact]
    public async Task CloseTicket_ArchivesWithClosedBy_OnlyOnce()
    {
        using var factory = new RecordingArchiveFactory();
        using var employee = await factory.CreateClientAsAsync("employee", "Employee#123");
        using var admin = await factory.CreateClientAsAsync("admin", "Admin#123");

        var ticket = await CreateTicketAsync(employee);

        var closed = await admin.PostAsync($"/api/tickets/{ticket.Id}/close", content: null);

        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        var call = Assert.Single(factory.Service.Calls);
        Assert.Equal(ticket.Id, call.TicketId);
        Assert.Equal("admin", call.ClosedBy);
        Assert.Equal(TicketStatuses.Closed, call.Status);

        // 重复关闭返回 409，且不会再次触发归档。
        var again = await admin.PostAsync($"/api/tickets/{ticket.Id}/close", content: null);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Single(factory.Service.Calls);
    }

    [Fact]
    public async Task ArchiveFailure_DoesNotBreakClose()
    {
        using var factory = new ThrowingArchiveFactory();
        using var employee = await factory.CreateClientAsAsync("employee", "Employee#123");
        using var admin = await factory.CreateClientAsAsync("admin", "Admin#123");

        var ticket = await CreateTicketAsync(employee);

        var closed = await admin.PostAsync($"/api/tickets/{ticket.Id}/close", content: null);

        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
    }

    private static async Task<Ticket> CreateTicketAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/tickets", new
        {
            title = "归档测试工单",
            device = "测试设备",
        });
        response.EnsureSuccessStatusCode();

        var ticket = await response.Content.ReadFromJsonAsync<Ticket>();
        Assert.NotNull(ticket);
        return ticket!;
    }

    private sealed class RecordingArchiveFactory : ApiFactory
    {
        public RecordingArchiveService Service { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISharePointArchiveService>();
                services.AddSingleton<ISharePointArchiveService>(Service);
            });
        }
    }

    private sealed class ThrowingArchiveFactory : ApiFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            base.ConfigureWebHost(builder);

            builder.ConfigureServices(services =>
            {
                services.RemoveAll<ISharePointArchiveService>();
                services.AddSingleton<ISharePointArchiveService, ThrowingArchiveService>();
            });
        }
    }

    private sealed class RecordingArchiveService : ISharePointArchiveService
    {
        public List<(int TicketId, string ClosedBy, string Status)> Calls { get; } = [];

        public Task<TicketArchiveResult?> ArchiveClosedTicketAsync(
            Ticket ticket,
            string closedBy,
            DateTimeOffset closedAt,
            CancellationToken ct = default)
        {
            Calls.Add((ticket.Id, closedBy, ticket.Status));
            return Task.FromResult<TicketArchiveResult?>(null);
        }
    }

    private sealed class ThrowingArchiveService : ISharePointArchiveService
    {
        public Task<TicketArchiveResult?> ArchiveClosedTicketAsync(
            Ticket ticket,
            string closedBy,
            DateTimeOffset closedAt,
            CancellationToken ct = default) =>
            throw new InvalidOperationException("模拟 SharePoint 归档故障");
    }
}
