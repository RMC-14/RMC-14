using Content.Shared._RMC14.Hallucination;
using Content.Shared._RMC14.Hallucination.Events;
using Content.Shared.Chat;
using Content.Shared.IdentityManagement;
using Content.Shared.Speech.Components;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.Hallucination;

public sealed partial class RMCHallucinationSystem
{
    private void InitializeBodies()
    {
        SubscribeLocalEvent<RMCHallucinationFakeBodyComponent, RMCHallucinateEvent>(OnFakeBody);
    }

    private void OnFakeBody(Entity<RMCHallucinationFakeBodyComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeBodies(args.Victim, ent);
    }

    private bool FakeBodies(Entity<RMCHallucinatingComponent> ent, Entity<RMCHallucinationFakeBodyComponent> settings)
    {
        var free = settings.Comp.MaxBodies - ent.Comp.FakeBodies.Count;
        if (free <= 0)
            return false;

        _candidates.Clear();
        _humanoids.Clear();
        _lookup.GetEntitiesInRange(Transform(ent).Coordinates, settings.Comp.CloneRange, _humanoids);
        foreach (var humanoid in _humanoids)
        {
            if (humanoid.Owner != ent.Owner && Transform(humanoid).MapID != MapId.Nullspace)
                _candidates.Add(humanoid);
        }

        if (_candidates.Count == 0)
            return false;

        var time = _timing.CurTime;
        var count = Math.Min(free, _random.Next(settings.Comp.SpawnMin, settings.Comp.SpawnMax + 1));
        var spawned = 0;
        for (var i = 0; i < count; i++)
        {
            if (!TryPickFloorInView(ent, out var coords, settings.Comp.MinDistance))
                break;

            var clone = _candidates.Count > 1 ? _random.PickAndTake(_candidates) : _candidates[0];
            var duration = RandomTime(settings.Comp.DurationMin, settings.Comp.DurationMax);
            var id = ent.Comp.NextBodyId++;
            ent.Comp.FakeBodies.Add(new RMCHallucinationBody
            {
                Id = id,
                Event = settings,
                Clone = clone,
                Coordinates = coords,
                End = time + duration,
                NextSpeak = time + RandomTime(settings.Comp.FirstSpeakMin, settings.Comp.FirstSpeakMax),
            });

            SendToVictim(ent, new RMCHallucinationBodyEvent(id, GetNetEntity(clone), GetNetCoordinates(coords), duration));
            SendRandomVisual(ent, settings.Comp.Blood, coords, duration);
            spawned++;
        }

        return spawned > 0;
    }

    private void UpdateFakeBodies(Entity<RMCHallucinatingComponent> ent)
    {
        var time = _timing.CurTime;
        for (var i = ent.Comp.FakeBodies.Count - 1; i >= 0; i--)
        {
            var body = ent.Comp.FakeBodies[i];
            if (time >= body.End ||
                Deleted(body.Clone) ||
                !body.Coordinates.IsValid(EntityManager) ||
                !TryComp(body.Event, out RMCHallucinationFakeBodyComponent? settings))
            {
                ent.Comp.FakeBodies.RemoveAt(i);
                continue;
            }

            if (time < body.NextSpeak)
                continue;

            body.NextSpeak = time + RandomTime(settings.SpeakMin, settings.SpeakMax);
            if (settings.BegLines.Count > 0 && _random.Prob(settings.BegChance))
                FakeBodyBeg(ent, body, settings);
            else
                FakeBodyGasp(ent, body, settings);
        }
    }

    private void FakeBodyBeg(Entity<RMCHallucinatingComponent> ent, RMCHallucinationBody body, RMCHallucinationFakeBodyComponent settings)
    {
        var name = Identity.Name(body.Clone, EntityManager, ent);
        var message = string.Format(_random.Pick(settings.BegLines), Name(ent));
        var wrapped = Loc.GetString("chat-manager-entity-whisper-wrap-message",
            ("entityName", FormattedMessage.EscapeText(name)),
            ("message", FormattedMessage.EscapeText(message)));

        SendToVictim(ent, new RMCHallucinationSpeechEvent(body.Id, true, ChatChannel.Whisper, message, wrapped));
    }

    private void FakeBodyGasp(Entity<RMCHallucinatingComponent> ent, RMCHallucinationBody body, RMCHallucinationFakeBodyComponent settings)
    {
        var name = Identity.Name(body.Clone, EntityManager, ent);
        var message = Loc.GetString("chat-emote-msg-gasp");
        var wrapped = Loc.GetString("chat-manager-entity-me-wrap-message",
            ("entityName", FormattedMessage.EscapeText(name)),
            ("entity", name),
            ("message", message));

        SendToVictim(ent, new RMCHallucinationSpeechEvent(body.Id, true, ChatChannel.Emotes, message, wrapped));

        if (TryComp(body.Clone, out VocalComponent? vocal) &&
            vocal.EmoteSounds is { } soundsId &&
            _prototypes.TryIndex(soundsId, out var sounds))
        {
            var sound = sounds.Sounds.GetValueOrDefault(settings.GaspEmote) ?? sounds.FallbackSound;
            if (sound != null)
                _audio.PlayStatic(sound, ent, body.Coordinates, sounds.GeneralParams);
        }
    }
}
