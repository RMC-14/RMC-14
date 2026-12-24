using Content.Server.Radio.Components;
using Content.Shared._RMC14.Hallucination;
using Content.Shared._RMC14.Hallucination.Events;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared._RMC14.Overwatch;
using Content.Shared.Chat;
using Content.Shared.Humanoid;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.Hallucination;

public sealed partial class RMCHallucinationSystem
{
    private void InitializeComms()
    {
        SubscribeLocalEvent<RMCHallucinationFakeRadioComponent, RMCHallucinateEvent>(OnFakeRadio);
        SubscribeLocalEvent<RMCHallucinationFakeAnnouncementComponent, RMCHallucinateEvent>(OnFakeAnnouncement);
        SubscribeLocalEvent<RMCHallucinationBodyMessageComponent, RMCHallucinateEvent>(OnBodyMessage);
        SubscribeLocalEvent<RMCHallucinationCallNameComponent, RMCHallucinateEvent>(OnCallName);
    }

    private void OnCallName(Entity<RMCHallucinationCallNameComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeCallName(args.Victim, ent.Comp);
    }

    private void OnFakeRadio(Entity<RMCHallucinationFakeRadioComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeRadio(args.Victim, ent.Comp);
    }

    private void OnFakeAnnouncement(Entity<RMCHallucinationFakeAnnouncementComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeAnnouncement(args.Victim, ent.Comp);
    }

    private void OnBodyMessage(Entity<RMCHallucinationBodyMessageComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeBodyMessage(args.Victim, ent.Comp);
    }

    private bool FakeRadio(Entity<RMCHallucinatingComponent> ent, RMCHallucinationFakeRadioComponent fakeRadio)
    {
        if (!TryComp(ent, out ActorComponent? actor) ||
            !TryComp(ent, out SquadMemberComponent? member) ||
            member.Squad is not { } squad ||
            !TryComp(squad, out SquadTeamComponent? team) ||
            team.Radio is not { } radio ||
            !_prototypes.TryIndex(radio, out var channel) ||
            !TryComp(ent, out WearingHeadsetComponent? wearing) ||
            !TryComp(wearing.Headset, out ActiveRadioComponent? activeRadio) ||
            !activeRadio.Channels.Contains(radio) ||
            fakeRadio.Lines.Count == 0)
        {
            return false;
        }

        _candidates.Clear();
        foreach (var squadmate in team.Members)
        {
            if (squadmate != ent.Owner && _mobState.IsAlive(squadmate))
                _candidates.Add(squadmate);
        }

        if (_candidates.Count == 0)
            return false;

        var speaker = _random.Pick(_candidates);
        var message = string.Format(_random.Pick(fakeRadio.Lines), Name(ent));
        var verb = _chat.GetSpeechVerb(speaker, message);
        var wrapped = Loc.GetString(verb.Bold ? "chat-radio-message-wrap-bold" : "chat-radio-message-wrap",
            ("color", channel.Color),
            ("fontType", verb.FontId),
            ("fontSize", verb.FontSize),
            ("verb", Loc.GetString(_random.Pick(verb.SpeechVerbStrings))),
            ("channel", $"\\[{channel.LocalizedName}\\]"),
            ("name", FormattedMessage.EscapeText(Name(speaker))),
            ("message", FormattedMessage.EscapeText(message)));

        _rmcChat.ChatMessageToOne(ChatChannel.Radio, message, wrapped, default, false, actor.PlayerSession.Channel);

        return true;
    }

    private bool FakeAnnouncement(Entity<RMCHallucinatingComponent> ent, RMCHallucinationFakeAnnouncementComponent announcement)
    {
        if (!TryComp(ent, out SquadMemberComponent? member) ||
            member.Squad is not { } squad ||
            announcement.OverwatchLines.Count == 0)
        {
            return false;
        }

        var netSquad = GetNetEntity(squad);
        var operators = new List<string>();
        var query = EntityQueryEnumerator<OverwatchConsoleComponent>();
        while (query.MoveNext(out var console))
        {
            if (console.Squad == netSquad && console.Operator is { } name)
                operators.Add(name);
        }

        if (operators.Count == 0)
            return false;

        var text = string.Format(_random.Pick(announcement.OverwatchLines), Name(ent));
        var overwatch = Loc.GetString("rmc-overwatch-console-announce-message",
            ("operatorName", _random.Pick(operators)),
            ("message", FormattedMessage.EscapeText(text)));
        _announce.AnnounceSingle(overwatch, ent, announcement.Sound);
        return true;
    }

    private bool FakeCallName(Entity<RMCHallucinatingComponent> ent, RMCHallucinationCallNameComponent callName)
    {
        if (callName.Lines.Count == 0 || PickUnseenSpeaker(ent) is not { } speaker)
            return false;

        var message = string.Format(_random.Pick(callName.Lines), Name(ent));
        var verb = _chat.GetSpeechVerb(speaker, message);
        var wrapped = Loc.GetString(verb.Bold ? "chat-manager-entity-say-bold-wrap-message" : "chat-manager-entity-say-wrap-message",
            ("entityName", FormattedMessage.EscapeText(Name(speaker))),
            ("verb", Loc.GetString(_random.Pick(verb.SpeechVerbStrings))),
            ("fontType", verb.FontId),
            ("fontSize", verb.FontSize),
            ("message", FormattedMessage.EscapeText(message)));

        SendToVictim(ent, new RMCHallucinationSpeechEvent(-1, false, ChatChannel.Local, message, wrapped));
        return true;
    }

    private EntityUid? PickUnseenSpeaker(Entity<RMCHallucinatingComponent> ent)
    {
        _candidates.Clear();
        if (TryComp(ent, out SquadMemberComponent? member) &&
            TryComp(member.Squad, out SquadTeamComponent? team))
        {
            foreach (var squadmate in team.Members)
            {
                if (IsUnseenSpeaker(ent, squadmate))
                    _candidates.Add(squadmate);
            }
        }

        if (_candidates.Count == 0)
        {
            var query = EntityQueryEnumerator<HumanoidAppearanceComponent>();
            while (query.MoveNext(out var uid, out _))
            {
                if (IsUnseenSpeaker(ent, uid))
                    _candidates.Add(uid);
            }
        }

        return _candidates.Count == 0 ? null : _random.Pick(_candidates);
    }

    private bool IsUnseenSpeaker(Entity<RMCHallucinatingComponent> ent, EntityUid speaker)
    {
        return speaker != ent.Owner &&
               _mobState.IsAlive(speaker) &&
               Transform(speaker).MapID == Transform(ent).MapID &&
               !_examine.InRangeUnOccluded(ent, speaker, ViewRange + 1);
    }

    private bool FakeBodyMessage(Entity<RMCHallucinatingComponent> ent, RMCHallucinationBodyMessageComponent bodyMessage)
    {
        if (bodyMessage.Lines.Count == 0)
            return false;

        var message = _random.Pick(bodyMessage.Lines);
        _rmcChat.ChatMessageToOne($"[color=red]{message}[/color]", ent);
        return true;
    }
}
