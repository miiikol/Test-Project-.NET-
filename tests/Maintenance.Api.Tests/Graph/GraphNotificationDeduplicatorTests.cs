using Maintenance.Api.Graph;
using Xunit;

namespace Maintenance.Api.Tests.Graph;

public sealed class GraphNotificationDeduplicatorTests
{
    [Fact]
    public void TryAdd_DuplicateKeyWithinTtl_ReturnsFalse()
    {
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero));
        var deduplicator = new GraphNotificationDeduplicator(time, TimeSpan.FromMinutes(5));

        Assert.True(deduplicator.TryAdd("sub-1|users/u1/events|created"));
        Assert.False(deduplicator.TryAdd("sub-1|users/u1/events|created"));
    }

    [Fact]
    public void TryAdd_DifferentKeys_ReturnsTrue()
    {
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero));
        var deduplicator = new GraphNotificationDeduplicator(time, TimeSpan.FromMinutes(5));

        Assert.True(deduplicator.TryAdd("key-1"));
        Assert.True(deduplicator.TryAdd("key-2"));
    }

    [Fact]
    public void TryAdd_SameKeyAfterTtl_ReturnsTrue()
    {
        var time = new ManualTimeProvider(new DateTimeOffset(2026, 12, 12, 8, 0, 0, TimeSpan.Zero));
        var deduplicator = new GraphNotificationDeduplicator(time, TimeSpan.FromMinutes(5));

        Assert.True(deduplicator.TryAdd("key-1"));
        time.Now = time.Now.AddMinutes(6);
        Assert.True(deduplicator.TryAdd("key-1"));
    }

    private sealed class ManualTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
