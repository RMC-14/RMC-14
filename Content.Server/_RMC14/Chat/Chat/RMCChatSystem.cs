using System.Linq;
using System.Text.RegularExpressions;
using Content.Server._RMC14.Admin;
using Content.Server._RMC14.Language.Systems;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.Radio.Components;
using Content.Server.Speech.EntitySystems;
using Content.Server.Speech.Prototypes;
using Content.Shared._RMC14.Chat;
using Content.Shared._RMC14.Language.Components;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Mentor.ImaginaryFriend;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Chat;
using Content.Shared.Database;
using Content.Shared.Ghost;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Radio;
using Content.Shared.Radio.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._RMC14.Chat.Chat;

public sealed partial class RMCChatSystem : SharedRMCChatSystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private LanguageSystem _language = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private RMCChatBansManager _rmcChatBans = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ReplacementAccentSystem _wordreplacement = default!;

    private EntityQuery<ImaginaryFriendComponent> _friendComponent;
    private EntityQuery<GhostComponent> _ghostQuery;
    private EntityQuery<MarineComponent> _marineQuery;
    private EntityQuery<XenoComponent> _xenoQuery;

    private static readonly ProtoId<ReplacementAccentPrototype> ChatSanitize = "CMChatSanitize";
    private static readonly ProtoId<ReplacementAccentPrototype> MarineChatSanitize = "CMChatSanitizeMarine";
    private static readonly ProtoId<ReplacementAccentPrototype> XenoChatSanitize = "CMChatSanitizeXeno";
    private static readonly Regex PrefixesRegex = new(@"^:(\w)+");

    private readonly List<ICommonSession> _toRemove = new();

    public override void Initialize()
    {
        base.Initialize();

        _friendComponent = GetEntityQuery<ImaginaryFriendComponent>();
        _ghostQuery = GetEntityQuery<GhostComponent>();
        _marineQuery = GetEntityQuery<MarineComponent>();
        _xenoQuery = GetEntityQuery<XenoComponent>();

        SubscribeLocalEvent<LanguageComponent, ChatMessageAfterGetRecipientsEvent>(OnLanguageGetRecipients);
        SubscribeLocalEvent<ImaginaryFriendComponent, ChatMessageAfterGetRecipientsEvent>(OnImaginaryFriendGetRecipients);
        SubscribeLocalEvent<RadioSpeakerComponent, ChatMessageAfterGetRecipientsEvent>(OnRadioSpeakerGetRecipients);
    }

    private void OnLanguageGetRecipients(Entity<LanguageComponent> ent, ref ChatMessageAfterGetRecipientsEvent args)
    {
        _toRemove.Clear();

        if (_friendComponent.HasComp(ent))
            return; // handled separately

        var speakerIsMarine = _marineQuery.HasComp(ent);
        var speakerIsXeno = _xenoQuery.HasComp(ent);
        foreach (var (session, _) in args.Recipients)
        {
            if (session.AttachedEntity is not { } sessionEntity)
                continue;

            if (sessionEntity == ent.Owner)
                continue;

            // Observers are allowed to see everything.
            if (_ghostQuery.HasComp(sessionEntity))
                continue;

            // If it's an IC message (speech, whispering, emotes, etc.), check if `ent` and `sessionEntity`'s language components allow them to communicate.
            if ((args.Channel & ChatChannel.IC) != 0)
            {
                if (!_language.CanSeeICMessage(sessionEntity, ent.AsNullable()))
                    _toRemove.Add(session);
                continue;
            }

            // If it's LOOC or something similar (not IC), only show it to members of the same faction.
            if (speakerIsMarine != _marineQuery.HasComp(sessionEntity) || speakerIsXeno != _xenoQuery.HasComp(sessionEntity))
                _toRemove.Add(session);
        }

        foreach (var session in _toRemove)
        {
            args.Recipients.Remove(session);
        }
    }

    private void OnImaginaryFriendGetRecipients(Entity<ImaginaryFriendComponent> ent, ref ChatMessageAfterGetRecipientsEvent args)
    {
        _toRemove.Clear();

        foreach (var (session, _) in args.Recipients)
        {
            if (_ghostQuery.HasComp(session.AttachedEntity))
                continue;

            if (ent.Comp.Imaginer != session.AttachedEntity)
                _toRemove.Add(session);
        }

        foreach (var session in _toRemove)
        {
            args.Recipients.Remove(session);
        }
    }

    private void OnRadioSpeakerGetRecipients(Entity<RadioSpeakerComponent> ent, ref ChatMessageAfterGetRecipientsEvent args)
    {
        _toRemove.Clear();

        foreach (var (session, _) in args.Recipients)
        {
            if (_xenoQuery.HasComp(session.AttachedEntity))
                _toRemove.Add(session);
        }

        foreach (var session in _toRemove)
        {
            args.Recipients.Remove(session);
        }
    }

    public override string SanitizeMessageReplaceWords(EntityUid source, string msg)
    {
        msg = _wordreplacement.ApplyReplacements(msg, ChatSystem.ChatSanitize_Accent);
        msg = _wordreplacement.ApplyReplacements(msg, ChatSanitize);

        var factionSanitize = HasComp<XenoComponent>(source) ? XenoChatSanitize : MarineChatSanitize;
        msg = _wordreplacement.ApplyReplacements(msg, factionSanitize);

        return msg;
    }

    public override void ChatMessageToOne(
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
        _chat.ChatMessageToOne(
            channel,
            message,
            wrappedMessage,
            source,
            hideChat,
            client,
            colorOverride,
            recordReplay,
            audioPath,
            audioVolume,
            author
        );
    }

    public override void ChatMessageToMany(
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
        _chat.ChatMessageToManyFiltered(
            filter,
            channel,
            message,
            wrappedMessage,
            source,
            hideChat,
            recordReplay,
            colorOverride,
            audioPath,
            audioVolume
        );
    }

    private bool IsValidRadioPrefix(EntityUid headset, string prefixPart)
    {
        if (prefixPart.Length != 2)
            return false;

        if (!TryComp(headset, out EncryptionKeyHolderComponent? keys))
            return false;

        var prefix = prefixPart[0];
        if (prefix == SharedChatSystem.RadioChannelAltPrefix)
            prefix = SharedChatSystem.RadioChannelPrefix;

        var keycode = char.ToLowerInvariant(prefixPart[1]);

        if (keycode == SharedChatSystem.DefaultChannelKey && keys.DefaultChannel != null)
            return true;

        foreach (var ch in _proto.EnumeratePrototypes<RadioChannelPrototype>())
        {
            if (!keys.Channels.Contains(ch.ID))
                continue;

            if (ch.RadioPrefix == prefix && ch.KeyCode == keycode)
                return true;
        }

        return false;
    }

    private bool IsValidRadioKey(EntityUid headset, char prefix, char keycode)
    {
        return IsValidRadioPrefix(headset, $"{prefix}{char.ToLowerInvariant(keycode)}");
    }

    public string GetRadioPrefix(EntityUid source, string message)
    {
        if (GetMultiBroadcastHeadset(source) is { } headset &&
            TryGetMultiBroadcastPrefixes(headset, message, out _, out var prefixLength))
        {
            return message[..prefixLength];
        }

        if (message.StartsWith(SharedChatSystem.RadioCommonPrefix))
            return message[..1];

        return string.Empty;
    }

    private Entity<HeadsetMultiBroadcastComponent>? GetMultiBroadcastHeadset(EntityUid source)
    {
        if (!HasComp<InventoryComponent>(source))
            return null;

        var ears = _inventory.GetSlotEnumerator(source, SlotFlags.EARS);
        while (ears.MoveNext(out var ear))
        {
            if (ear.ContainedEntity is not { } contained)
                continue;

            if (TryComp(contained, out HeadsetMultiBroadcastComponent? headset))
                return (contained, headset);
        }

        return null;
    }

    private bool TryGetMultiBroadcastPrefixes(
        Entity<HeadsetMultiBroadcastComponent> headset,
        string message,
        out List<string> validPrefixes,
        out int prefixLength)
    {
        validPrefixes = new List<string>();
        prefixLength = 0;

        if (message.Length < 2)
            return false;

        var sharedPrefix = message[0];
        if (sharedPrefix != SharedChatSystem.RadioChannelPrefix &&
            sharedPrefix != SharedChatSystem.RadioChannelAltPrefix)
        {
            return false;
        }

        for (var i = 1; i < message.Length; i++)
        {
            var keycode = char.ToLowerInvariant(message[i]);
            if (char.IsWhiteSpace(keycode))
            {
                prefixLength = i;
                break;
            }

            if (!IsValidRadioKey(headset, sharedPrefix, keycode))
            {
                prefixLength = i;
                break;
            }

            validPrefixes.Add($"{sharedPrefix}{keycode}");
            prefixLength = i + 1;
        }

        var count = Math.Min(validPrefixes.Count, headset.Comp.Maximum);
        validPrefixes = validPrefixes.Take(count).ToList();
        return validPrefixes.Count >= 2;
    }

    public List<string>? TryMultiBroadcast(EntityUid source, string message)
    {
        if (GetMultiBroadcastHeadset(source) is not { } headset ||
            !TryGetMultiBroadcastPrefixes(headset, message, out var validPrefixes, out var prefixLength))
        {
            return null;
        }

        var time = _timing.CurTime;
        var messages = new List<string>(validPrefixes.Count);
        var messageBody = message[prefixLength..];

        for (var idx = 0; idx < validPrefixes.Count; idx++)
        {
            messages.Add($"{validPrefixes[idx]}{messageBody}");
        }

        var timeLeft = headset.Comp.Last + headset.Comp.Cooldown - time;
        if (headset.Comp.Last != null &&
            timeLeft != null &&
            timeLeft.Value > TimeSpan.Zero)
        {
            _popup.PopupEntity(
                $"You've used the multi-broadcast system too recently, wait {timeLeft.Value.TotalSeconds:F0} more seconds.",
                source,
                source,
                PopupType.MediumCaution
            );

            messages.Clear();
            return messages;
        }

        headset.Comp.Last = time;
        Dirty(headset);
        return messages;
    }

    public override bool ServerIsChatBanned(ICommonSession player, ChatChannel channel)
    {
        var type = channel switch
        {
            ChatChannel.Dead => ChatType.Dead,
            ChatChannel.LOOC => ChatType.Looc,
            ChatChannel.OOC => ChatType.Ooc,
            _ => ChatType.None,
        };

        return type != ChatType.None && _rmcChatBans.IsChatBanned(player.UserId, type);
    }
}
