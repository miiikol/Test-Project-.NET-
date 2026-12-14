using Microsoft.Agents.Core.Models;
using TicketBot.Proactive;
using Xunit;

namespace TicketBot.Tests;

public sealed class ConversationReferenceStoreTests
{
    [Fact]
    public void Save_KeepsLatestReferencePerConversation()
    {
        var store = new ConversationReferenceStore();

        store.Save(Reference("conv-1", "activity-1"));
        store.Save(Reference("conv-1", "activity-2"));
        store.Save(Reference("conv-2", "activity-3"));

        Assert.Equal(2, store.Count);
        Assert.Contains(store.GetAll(), reference => reference.ActivityId == "activity-2");
    }

    [Fact]
    public void Save_WithoutConversationId_IsIgnored()
    {
        var store = new ConversationReferenceStore();

        store.Save(new ConversationReference { ChannelId = "emulator" });

        Assert.Equal(0, store.Count);
    }

    private static ConversationReference Reference(string conversationId, string activityId) =>
        new()
        {
            Conversation = new ConversationAccount { Id = conversationId },
            ActivityId = activityId,
            ChannelId = "emulator",
        };
}
