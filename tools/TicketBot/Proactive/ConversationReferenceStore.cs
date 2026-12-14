using System.Collections.Concurrent;
using Microsoft.Agents.Core.Models;

namespace TicketBot.Proactive;

/// <summary>
/// 进程内会话引用存储。真实多实例/持久化场景应改为 Cosmos DB / SQL / Redis。
/// </summary>
public sealed class ConversationReferenceStore
{
    private readonly ConcurrentDictionary<string, ConversationReference> _references =
        new(StringComparer.Ordinal);

    public void Save(ConversationReference reference)
    {
        var key = reference.Conversation?.Id;
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        _references[key] = reference;
    }

    public IReadOnlyList<ConversationReference> GetAll() => _references.Values.ToList();

    public int Count => _references.Count;
}
