using Microsoft.Agents.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MsOptions = Microsoft.Extensions.Options.Options;
using TicketBot.Api;
using TicketBot.Bot;
using TicketBot.Options;
using Xunit;

namespace TicketBot.Tests;

public sealed class TicketBotResponderTests
{
    private static readonly TicketSummary Ticket = new(
        4,
        "打印机卡纸",
        "PRN-02",
        "Open",
        new DateTime(2026, 12, 14, 1, 0, 0, DateTimeKind.Utc));

    [Fact]
    public async Task PlainText_IsEchoed()
    {
        var responder = CreateResponder(new FakeReader());

        var reply = await responder.CreateReplyAsync("你好");

        Assert.Equal("Echo: 你好", reply.Text);
        Assert.Empty(reply.Attachments ?? []);
    }

    [Fact]
    public async Task HelpCommand_ReturnsUsage()
    {
        var responder = CreateResponder(new FakeReader());

        var reply = await responder.CreateReplyAsync("/help");

        Assert.Contains("/ticket 4", reply.Text);
        Assert.Contains("查询工单 4", reply.Text);
    }

    [Fact]
    public async Task Lookup_ReturnsAdaptiveCard()
    {
        var responder = CreateResponder(new FakeReader { Ticket = Ticket });

        var reply = await responder.CreateReplyAsync("查询工单 4");

        var attachment = Assert.Single(reply.Attachments!);
        Assert.Equal("application/vnd.microsoft.card.adaptive", attachment.ContentType);
    }

    [Fact]
    public async Task Lookup_NotFound_ReturnsFriendlyText()
    {
        var responder = CreateResponder(new FakeReader { Ticket = null });

        var reply = await responder.CreateReplyAsync("/ticket 99");

        Assert.Contains("未找到工单 #99", reply.Text);
        Assert.Empty(reply.Attachments ?? []);
    }

    [Fact]
    public async Task Lookup_ApiFailure_ReturnsFriendlyText()
    {
        var responder = CreateResponder(new FakeReader { Exception = new TicketApiException(500, "boom") });

        var reply = await responder.CreateReplyAsync("/ticket 4");

        Assert.Contains("HTTP 500", reply.Text);
    }

    private static TicketBotResponder CreateResponder(ITicketReader reader) =>
        new(
            reader,
            MsOptions.Create(new TicketBotOptions
            {
                TicketOpenUrlTemplate = "http://localhost:18080/api/tickets/{id}",
            }),
            NullLogger<TicketBotResponder>.Instance);

    private sealed class FakeReader : ITicketReader
    {
        public TicketSummary? Ticket { get; init; }

        public Exception? Exception { get; init; }

        public Task<TicketSummary?> GetTicketAsync(int id, CancellationToken ct = default) =>
            Exception is not null
                ? Task.FromException<TicketSummary?>(Exception)
                : Task.FromResult(Ticket);

        public Task<IReadOnlyList<TicketSummary>> ListStaleAsync(
            TimeSpan staleAfter,
            CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TicketSummary>>([]);
    }
}

