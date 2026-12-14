using Microsoft.Agents.Core.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MsOptions = Microsoft.Extensions.Options.Options;
using TicketBot.Api;
using TicketBot.Options;
using TicketBot.Proactive;
using Xunit;

namespace TicketBot.Tests;

public sealed class TicketTimeoutScannerTests
{
    private static readonly TicketSummary StaleTicket = new(
        1,
        "旧工单",
        "EQ-001",
        "Open",
        new DateTime(2026, 12, 14, 8, 0, 0, DateTimeKind.Utc));

    [Fact]
    public async Task Scan_SendsOncePerTicketAndConversation()
    {
        var store = new ConversationReferenceStore();
        store.Save(Reference("conv-1"));
        var channel = new FakeChannel();
        var scanner = CreateScanner(new FakeReader([StaleTicket]), store, channel);

        Assert.Equal(1, await scanner.ScanAsync());
        Assert.Equal(0, await scanner.ScanAsync());
        Assert.Single(channel.Sent);
    }

    [Fact]
    public async Task Scan_NoConversations_SkipsTicketLookup()
    {
        var reader = new FakeReader([StaleTicket]);
        var channel = new FakeChannel();
        var scanner = CreateScanner(reader, new ConversationReferenceStore(), channel);

        Assert.Equal(0, await scanner.ScanAsync());
        Assert.Equal(0, reader.Calls);
        Assert.Empty(channel.Sent);
    }

    [Fact]
    public async Task Scan_SendFailure_IsRetriedNextRound()
    {
        var store = new ConversationReferenceStore();
        store.Save(Reference("conv-1"));
        var channel = new FakeChannel { FailuresRemaining = 1 };
        var scanner = CreateScanner(new FakeReader([StaleTicket]), store, channel);

        Assert.Equal(0, await scanner.ScanAsync());
        Assert.Equal(1, await scanner.ScanAsync());
        Assert.Single(channel.Sent);
    }

    private static TicketTimeoutScanner CreateScanner(
        ITicketReader reader,
        ConversationReferenceStore store,
        IProactiveChannel channel) =>
        new(
            reader,
            store,
            channel,
            MsOptions.Create(new TicketBotOptions
            {
                TicketOpenUrlTemplate = "http://localhost:18080/api/tickets/{id}",
                Proactive = new ProactiveOptions { StaleAfterMinutes = 60 },
            }),
            new FixedTimeProvider(new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero)),
            NullLogger<TicketTimeoutScanner>.Instance);

    private static ConversationReference Reference(string conversationId) =>
        new()
        {
            Conversation = new ConversationAccount { Id = conversationId },
            ChannelId = "emulator",
        };

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeReader(IReadOnlyList<TicketSummary> stale) : ITicketReader
    {
        public int Calls { get; private set; }

        public Task<TicketSummary?> GetTicketAsync(int id, CancellationToken ct = default) =>
            Task.FromResult<TicketSummary?>(null);

        public Task<IReadOnlyList<TicketSummary>> ListStaleAsync(
            TimeSpan staleAfter,
            CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(stale);
        }
    }

    private sealed class FakeChannel : IProactiveChannel
    {
        public int FailuresRemaining { get; set; }

        public List<(ConversationReference Reference, IActivity Activity)> Sent { get; } = [];

        public Task SendAsync(
            ConversationReference reference,
            IActivity activity,
            CancellationToken ct = default)
        {
            if (FailuresRemaining > 0)
            {
                FailuresRemaining--;
                return Task.FromException(new InvalidOperationException("模拟发送失败"));
            }

            Sent.Add((reference, activity));
            return Task.CompletedTask;
        }
    }
}

