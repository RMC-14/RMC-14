using Content.Server._RMC14.Popups;
using Content.Server.Chat.Systems;
using Content.Server.Speech.EntitySystems;
using Content.Shared._RMC14.Emote;
using Content.Shared.Chat.Prototypes;
using Content.Shared.IdentityManagement;
using Content.Shared.Popups;
using Content.Shared.Speech;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Replays;
using Robust.Shared.Timing;

namespace Content.Server._RMC14.Emote;

public sealed partial class RMCEmoteSystem : SharedRMCEmoteSystem
{
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private IReplayRecordingManager _replay = default!;
    [Dependency] private RMCPopupSystem _rmcPopup = default!;
    [Dependency] private IGameTiming _timing = default!;


    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EmoteCooldownComponent, ScreamActionEvent>(OnCooldownScreamAction, before: [typeof(VocalSystem)]);
    }

    private void OnCooldownScreamAction(Entity<EmoteCooldownComponent> ent, ref ScreamActionEvent args)
    {
        // always allow off-cooldown scream action emote
        ResetCooldown((ent, ent));
    }

    public override void TryEmoteWithChat(
        EntityUid source,
        ProtoId<EmotePrototype> emote,
        bool hideLog = false,
        string? nameOverride = null,
        bool ignoreActionBlocker = false,
        bool forceEmote = false,
        TimeSpan? cooldown = null)
    {
        var recently = EnsureComp<RecentlyEmotedComponent>(source);
        var time = _timing.CurTime;
        if (recently.Emotes.TryGetValue(emote, out var next) &&
            time < next)
        {
            return;
        }

        recently.Emotes[emote] = time + cooldown ?? recently.Cooldown;
        _chat.TryEmoteWithChat(
            source,
            emote,
            ChatTransmitRange.Normal,
            hideLog,
            nameOverride,
            ignoreActionBlocker,
            forceEmote
        );
    }

    protected override void PopupHandEmoteOthers(EntityUid user, EntityUid target, LocId message, bool attempt)
    {
        if (attempt && !_rmcPopup.ShouldPopup(user))
            return;

        var type = attempt ? PopupType.Medium : PopupType.Small;
        var others = Filter.PvsExcept(user);

        // The target receives the invitation here and predicts the completion locally.
        if (!attempt)
            others.RemovePlayerByAttachedEntity(target);

        foreach (var session in others.Recipients)
        {
            if (session.AttachedEntity is not { } viewer)
                continue;

            var popup = Loc.GetString(message,
                ("ent", Identity.Name(user, EntityManager, viewer)),
                ("target", Identity.Name(target, EntityManager, viewer)));
            _popup.PopupEntity(popup, user, session, type);
        }

        if (_replay.IsRecording)
        {
            var popup = Loc.GetString(message, ("ent", user), ("target", target));
            _replay.RecordServerMessage(new PopupEntityEvent(popup, type, GetNetEntity(user)));
        }
    }
}
