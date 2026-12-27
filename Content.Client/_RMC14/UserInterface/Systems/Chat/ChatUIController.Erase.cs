// ReSharper disable CheckNamespace

using System.Collections;
using System.Linq;
using Content.Client.UserInterface.Systems.Chat.Widgets;
using Content.Shared.Chat;

namespace Content.Client.UserInterface.Systems.Chat;

public readonly record struct ChatHistoryEntry(long Id, ChatMessage Msg);

public sealed partial class ChatUIController
{
    private static readonly TimeSpan ChatEraseBudget = TimeSpan.FromMilliseconds(1);
    private readonly List<(MsgDeleteChatMessagesBy Request, long LastMessageId)> _eraseRequests = new();
    private readonly Queue<(ChatBox Chat, IEnumerator Rows)> _eraseQueue = new();
    private long _lastMessageId;

    private ChatHistoryEntry CreateHistoryEntry(ChatMessage message) => new(++_lastMessageId, message);

    private void UpdateChatErase()
    {
        if (_eraseQueue.Count == 0 && _eraseRequests.Count == 0)
            return;

        var deadline = _timing.RealTime + ChatEraseBudget;
        if (_eraseQueue.Count == 0)
            StartChatErase();

        try
        {
            while (_eraseQueue.TryPeek(out var work) && _timing.RealTime < deadline)
            {
                if (!_chats.Contains(work.Chat) || !work.Rows.MoveNext())
                    _eraseQueue.Dequeue();
            }
        }
        catch (Exception e)
        {
            _sawmill.Error($"Error removing chat messages:\n{e}");
            if (_eraseQueue.TryDequeue(out var failed))
                failed.Chat.Repopulate();
        }
    }

    private void StartChatErase()
    {
        var requests = _eraseRequests.ToArray();
        _eraseRequests.Clear();

        bool ShouldErase(ChatHistoryEntry entry)
        {
            foreach (var (request, lastMessageId) in requests)
            {
                if (entry.Id > lastMessageId)
                    continue;

                // Matching by entity can erase another player's messages.
                if (entry.Msg.SenderKey == request.Key || request.Entities.Contains(entry.Msg.SenderEntity))
                    return true;
            }

            return false;
        }

        var erasedChannels = new HashSet<ChatChannel>();
        History.RemoveAll(line =>
        {
            if (!ShouldErase(line.Entry))
                return false;

            erasedChannels.Add(line.Entry.Msg.Channel);
            return true;
        });

        if (erasedChannels.Count == 0)
            return;

        Predicate<ChatHistoryEntry> shouldErase = ShouldErase;
        foreach (var chat in _chats.OrderByDescending(chat => chat.VisibleInTree))
        {
            if (!erasedChannels.Any(chat.ChatInput.FilterButton.Popup.IsActive))
                continue;

            _eraseQueue.Enqueue((chat, chat.EraseMessages(shouldErase)));
        }
    }
}
