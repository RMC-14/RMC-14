// ReSharper disable CheckNamespace

using System.Collections;
using Content.Client._RMC14.Chat;
using Content.Shared.Chat;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.Systems.Chat.Widgets;

public partial class ChatBox
{
    private readonly List<ChatRow> _rows = new();
    private long _repeatCutoff;
    private int _historyVersion;

    public void AddLine(ChatHistoryEntry entry)
    {
        var chat = _entManager.SystemOrNull<RMCChatSystem>();
        if (chat is not { RepeatEnabled: true })
            _repeatCutoff = entry.Id;
        else if (chat.TryFindRepetition(_rows, _repeatCutoff, entry.Msg, out var index))
        {
            var row = _rows[index];
            (row.Repeats ??= new()).Add(entry);
            SetRow(index, row);
            return;
        }

        var formatted = FormatLine(entry.Msg);
        Contents.AddMessage(formatted, tagsAllowed: null);
        _rows.Add(new ChatRow(entry, formatted));
    }

    private FormattedMessage FormatLine(ChatMessage msg)
    {
        var formatted = new FormattedMessage(3);
        formatted.PushColor(msg.MessageColorOverride ?? msg.Channel.TextColor());
        if (!string.IsNullOrWhiteSpace(msg.LanguageIcon))
            formatted.AddMarkupOrThrow($"[langicon language=\"{FormattedMessage.EscapeText(msg.LanguageIcon)}\"][/langicon]");

        formatted.AddMarkupOrThrow(msg.WrappedMessage);

        formatted.Pop();
        return FilterProblematicTags(formatted);
    }

    private void ClearHistoryRows()
    {
        _historyVersion++;
        _repeatCutoff = 0;
        _rows.Clear();
    }

    public IEnumerator EraseMessages(Predicate<ChatHistoryEntry> shouldErase)
    {
        var version = _historyVersion;
        for (var i = _rows.Count - 1; i >= 0 && version == _historyVersion; i--)
        {
            EraseRow(i, shouldErase);

            for (var j = i; j + 1 < _rows.Count && _rows[j].First.Id > _rows[j + 1].First.Id; j++)
            {
                var row = _rows[j];
                SetRow(j, _rows[j + 1]);
                SetRow(j + 1, row);
                yield return null;

                if (version != _historyVersion)
                    yield break;
            }

            yield return null;
        }
    }

    private void EraseRow(int index, Predicate<ChatHistoryEntry> shouldErase)
    {
        var row = _rows[index];
        var removed = row.Repeats?.RemoveAll(shouldErase) ?? 0;
        if (shouldErase(row.First))
        {
            if (row.Repeats is not { Count: > 0 } repeats)
            {
                Contents.RemoveEntry(index);
                _rows.RemoveAt(index);
                return;
            }

            row.First = repeats[0];
            repeats.RemoveAt(0);
            row.FormattedMessage = FormatLine(row.First.Msg);
        }
        else if (removed == 0)
            return;

        if (row.Repeats is { Count: 0 })
            row.Repeats = null;

        SetRow(index, row);
    }

    private void SetRow(int index, ChatRow row)
    {
        var message = row.FormattedMessage;
        if (row.Count > 1)
        {
            message = new FormattedMessage(message);
            message.AddMarkupPermissive($" [color=red]x{row.Count}[/color]");
        }

        Contents.SetMessage(index, message, tagsAllowed: null);
        _rows[index] = row;
    }
}
