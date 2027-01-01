using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Chat;
using Content.Shared.Chat;
using Robust.Shared.Configuration;

namespace Content.Client._RMC14.Chat;

public sealed partial class RMCChatSystem : SharedRMCChatSystem
{
    [Dependency] private IConfigurationManager _config = default!;

    private int _repeatHistory;

    public bool RepeatEnabled { get; private set; }

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_config, RMCCVars.RMCChatRepeatEnabled, v => RepeatEnabled = v, true);
        Subs.CVar(_config, RMCCVars.RMCChatRepeatHistory, v => _repeatHistory = v, true);
    }

    public bool TryFindRepetition(List<ChatRow> rows, long repeatCutoff, ChatMessage message, out int index)
    {
        var start = _repeatHistory > 0 ? Math.Max(0, rows.Count - _repeatHistory) : 0;
        for (index = start; index < rows.Count; index++)
        {
            var first = rows[index].First;
            var old = first.Msg;
            if (first.Id <= repeatCutoff ||
                !old.Message.Equals(message.Message) ||
                old.Channel != message.Channel ||
                old.LanguageIcon != message.LanguageIcon)
            {
                continue;
            }

            if (message.RepeatCheckSender && old.SenderEntity != message.SenderEntity)
                continue;

            return true;
        }

        index = -1;
        return false;
    }
}
