using Content.Client.UserInterface.Systems.Chat;
using Robust.Shared.Utility;

namespace Content.Client._RMC14.Chat;

public struct ChatRow(ChatHistoryEntry first, FormattedMessage formattedMessage)
{
    public ChatHistoryEntry First = first;
    public FormattedMessage FormattedMessage = formattedMessage;
    public List<ChatHistoryEntry>? Repeats;
    public readonly int Count => 1 + (Repeats?.Count ?? 0);
}
