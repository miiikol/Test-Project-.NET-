using System.Collections.Concurrent;

namespace Maintenance.Api.Graph;

/// <summary>
/// 变更通知去重：同一 subscriptionId + resource + changeType 在 TTL 内只处理一次。
/// </summary>
public sealed class GraphNotificationDeduplicator
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _seen = new(StringComparer.Ordinal);
    private readonly TimeProvider _timeProvider;
    private readonly TimeSpan _ttl;

    public GraphNotificationDeduplicator()
        : this(TimeProvider.System, TimeSpan.FromMinutes(5))
    {
    }

    public GraphNotificationDeduplicator(TimeProvider timeProvider, TimeSpan ttl)
    {
        _timeProvider = timeProvider;
        _ttl = ttl;
    }

    public bool TryAdd(string key)
    {
        var now = _timeProvider.GetUtcNow();

        if (_seen.TryGetValue(key, out var seenAt) && now - seenAt <= _ttl)
        {
            return false;
        }

        _seen[key] = now;

        if (_seen.Count > 1_000)
        {
            Purge(now);
        }

        return true;
    }

    private void Purge(DateTimeOffset now)
    {
        foreach (var entry in _seen)
        {
            if (now - entry.Value > _ttl)
            {
                _seen.TryRemove(entry.Key, out _);
            }
        }
    }
}
