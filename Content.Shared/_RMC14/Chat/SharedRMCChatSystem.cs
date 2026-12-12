using System.Diagnostics.CodeAnalysis;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared._RMC14.Mobs;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Chat;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Shared._RMC14.Chat;

public abstract partial class SharedRMCChatSystem : EntitySystem
{
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedRMCGhostSystem _rmcGhost = default!;
    [Dependency] private SquadSystem _squadSystem = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<MarineComponent, ChatGetPrefixEvent>(OnMarineGetPrefix);
        SubscribeLocalEvent<XenoComponent, ChatGetPrefixEvent>(OnXenoGetPrefix);
    }

    private void OnMarineGetPrefix(Entity<MarineComponent> ent, ref ChatGetPrefixEvent args)
    {
        if (args.Channel?.ID == SharedChatSystem.HivemindChannel.Id)
            args.Channel = null;
    }

    private void OnXenoGetPrefix(Entity<XenoComponent> ent, ref ChatGetPrefixEvent args)
    {
        if (args.Channel?.ID != SharedChatSystem.HivemindChannel.Id)
            args.Channel = null;
    }

    public virtual string SanitizeMessageReplaceWords(EntityUid source, string msg)
    {
        return msg;
    }

    public string SanitizeMessage(EntityUid source, string msg)
    {
        msg = SanitizeMessageReplaceWords(source, msg);
        msg = _chat.SanitizeMessageCapital(msg);
        return _chat.SanitizeMessageCapitalizeTheWordI(msg);
    }

    public virtual void ChatMessageToOne(
        ChatChannel channel,
        string message,
        string wrappedMessage,
        EntityUid source,
        bool hideChat,
        INetChannel client,
        Color? colorOverride = null,
        bool recordReplay = false,
        string? audioPath = null,
        float audioVolume = 0,
        NetUserId? author = null)
    {
    }

    public void ChatMessageToOne(
        string message,
        EntityUid target,
        ChatChannel channel = ChatChannel.Local,
        bool hideChat = false,
        Color? colorOverride = null,
        bool recordReplay = false,
        string? audioPath = null,
        float audioVolume = 0,
        NetUserId? author = null)
    {
        if (!TryComp(target, out ActorComponent? actor))
            return;

        ChatMessageToOne(channel,
            message,
            message,
            default,
            hideChat,
            actor.PlayerSession.Channel,
            colorOverride,
            recordReplay,
            audioPath,
            audioVolume,
            author
        );
    }

    public virtual void ChatMessageToMany(
        string message,
        string wrappedMessage,
        Filter filter,
        ChatChannel channel,
        EntityUid source = default,
        bool hideChat = false,
        Color? colorOverride = null,
        bool recordReplay = false,
        string? audioPath = null,
        float audioVolume = 0,
        NetUserId? author = null)
    {
    }

    public virtual void Emote(
        EntityUid source,
        string message,
        string? nameOverride = null,
        bool checkRadioPrefix = true,
        bool ignoreActionBlocker = false)
    {
    }

    public string? ColorizeSpeakerNameBySquadOrNull(ChatMessage msg)
    {
        if (TryGetSquadNameColor(GetEntity(msg.SenderEntity), out var squadColor))
        {
            msg.WrappedMessage = SharedChatSystem.InjectTagInsideTag(
                msg,
                outerTag: "Name",
                innerTag: "color",
                tagParameter: squadColor.ToHex());
            return msg.WrappedMessage;
        }

        return null;
    }

    public bool TryGetSquadNameColor(EntityUid speaker, out Color color)
    {
        color = default;
        return _config.GetCVar(RMCCVars.RMCChatSquadColorMode) &&
               _squadSystem.TryGetSquadMemberColor(speaker, out color, accessible: true);
    }

    public virtual bool ServerIsChatBanned(ICommonSession player, ChatChannel channel)
    {
        return false;
    }

    public bool CanChat(ICommonSession? player, ChatChannel channel, [NotNullWhen(false)] out string? message)
    {
        message = null;
        if (player == null)
            return true;

        if (ServerIsChatBanned(player, channel))
        {
            message = Loc.GetString("rmc-chat-bans-banned");
            return false;
        }

        return true;
    }
}
