using System.Numerics;
using Content.Shared._RMC14.BlurredVision;
using Content.Shared._RMC14.Hallucination;
using Content.Shared._RMC14.Hallucination.Events;
using Content.Shared._RMC14.Stun;
using Content.Shared.Bed.Sleep;
using Content.Shared.Chat;
using Content.Shared.Humanoid;
using Content.Shared.Maps;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.Hallucination;

public sealed partial class RMCHallucinationSystem
{
    private readonly List<EntityUid> _attackerClones = new();
    private TimeSpan _attackerClonesRefreshAt;

    private void InitializeAttacker()
    {
        SubscribeLocalEvent<RMCHallucinationFakeAttackerComponent, RMCHallucinateEvent>(OnFakeAttacker);

        SubscribeNetworkEvent<RMCHallucinationAttackerHitEvent>(OnAttackerHit);
    }

    private void OnFakeAttacker(Entity<RMCHallucinationFakeAttackerComponent> ent, ref RMCHallucinateEvent args)
    {
        args.Handled = FakeAttack(args.Victim, ent);
    }

    private void OnAttackerHit(RMCHallucinationAttackerHitEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } victim ||
            !TryComp(victim, out RMCHallucinatingComponent? hallucinating) ||
            FindAttacker(hallucinating, msg.Id) is not { RemoveAt: null } attacker ||
            !TryComp(attacker.Event, out RMCHallucinationFakeAttackerComponent? settings))
        {
            return;
        }

        var time = _timing.CurTime;
        if (time < attacker.NextHitBack)
            return;

        if (GetEntity(msg.Weapon) is not { Valid: true } weapon ||
            weapon == victim ||
            !_hands.IsHolding(victim, weapon) ||
            !TryComp(weapon, out MeleeWeaponComponent? melee))
        {
            return;
        }

        if (!TryGetLocalPosition(victim, attacker.Grid, out var victimPosition) ||
            Vector2.Distance(victimPosition, attacker.Position) > settings.HitBackRange)
        {
            return;
        }

        var rate = _melee.GetAttackRate(weapon, victim, melee);
        if (rate > 0)
            attacker.NextHitBack = time + TimeSpan.FromSeconds(settings.HitBackCooldownMultiplier / rate);

        var force = (float) _melee.GetDamage(weapon, victim, melee).GetTotal();
        attacker.Health -= force;

        BackOff(settings, attacker, victimPosition);

        PopupOthers(victim, name => $"{name} flails around wildly.", PopupType.SmallCaution);
        _audio.PlayGlobal(settings.WeaponHitSound, victim);
        ShowMessage(victim, $"{attacker.Name} has been attacked by {Name(victim)}");
    }

    private static RMCHallucinationAttacker? FindAttacker(RMCHallucinatingComponent hallucinating, int id)
    {
        foreach (var attacker in hallucinating.Attackers)
        {
            if (attacker.Id == id)
                return attacker;
        }

        return null;
    }

    private bool FakeAttack(Entity<RMCHallucinatingComponent> ent, Entity<RMCHallucinationFakeAttackerComponent> settings)
    {
        if (Transform(ent).GridUid is not { } grid || !TryGetLocalPosition(ent, grid, out var position))
            return false;

        if (PickAttackerClone(settings.Comp) is not { } clone)
            return false;

        EntityUid? weapon = null;
        foreach (var held in _hands.EnumerateHeld(clone))
        {
            weapon = held;
            break;
        }

        EntProtoId? animation = null;
        if (TryComp(weapon, out MeleeWeaponComponent? weaponMelee))
            animation = weaponMelee.Animation;
        else if (weapon == null && TryComp(clone, out MeleeWeaponComponent? unarmed))
            animation = unarmed.Animation;

        SoundSpecifier? footstep = null;
        var hasShoes = false;
        if (TryComp(clone, out FootstepModifierComponent? cloneFootstep))
        {
            footstep = cloneFootstep.FootstepSoundCollection;
        }
        else if (_inventory.TryGetSlotEntity(clone, "shoes", out var shoes))
        {
            hasShoes = true;
            if (TryComp(shoes, out FootstepModifierComponent? shoeFootstep))
                footstep = shoeFootstep.FootstepSoundCollection;
        }

        var time = _timing.CurTime;
        var attacker = new RMCHallucinationAttacker
        {
            Id = ent.Comp.NextAttackerId++,
            Event = settings,
            Clone = clone,
            Name = Name(clone),
            Weapon = weapon == null ? null : Name(weapon.Value),
            WeaponEntity = weapon,
            Animation = animation,
            FootstepSound = footstep,
            HasShoes = hasShoes,
            Grid = grid,
            Position = position + _random.NextAngle().ToVec() * settings.Comp.SpawnDistance,
            VictimInside = false,
            End = time + settings.Comp.Lifetime,
            NextProcess = time + settings.Comp.ProcessEvery,
            NextSync = time + settings.Comp.SyncEvery,
            NextSpeak = time + RandomTime(settings.Comp.SpeakMin, settings.Comp.SpeakMax),
        };

        if (TryComp(clone, out MobMoverComponent? mobMover))
        {
            attacker.StepDistance = mobMover.StepSoundMoveDistanceWalking;
            attacker.FootstepVariation = mobMover.FootstepVariation;
        }

        ent.Comp.Attackers.Add(attacker);

        if (TryComp(ent, out ActorComponent? actor))
            _pvsOverride.AddSessionOverride(clone, actor.PlayerSession);

        SendToVictim(ent, new RMCHallucinationAttackerSpawnEvent(attacker.Id, GetNetEntity(clone), GetNetCoordinates(new EntityCoordinates(grid, attacker.Position))));

        return true;
    }

    private EntityUid? PickAttackerClone(RMCHallucinationFakeAttackerComponent settings)
    {
        var time = _timing.CurTime;
        if (time >= _attackerClonesRefreshAt)
        {
            _attackerClonesRefreshAt = time + settings.ClonesRefreshEvery;
            _attackerClones.Clear();

            var query = EntityQueryEnumerator<HumanoidAppearanceComponent, MobStateComponent>();
            while (query.MoveNext(out var uid, out _, out _))
            {
                _attackerClones.Add(uid);
            }
        }

        var i = 0;
        while (i < _attackerClones.Count)
        {
            var pick = _random.Next(i, _attackerClones.Count);
            var uid = _attackerClones[pick];

            if (TerminatingOrDeleted(uid) || !TryComp(uid, out MobStateComponent? mobState))
            {
                _attackerClones[pick] = _attackerClones[^1];
                _attackerClones.RemoveAt(_attackerClones.Count - 1);
                continue;
            }

            _attackerClones[pick] = _attackerClones[i];
            _attackerClones[i] = uid;
            i++;

            if (mobState.CurrentState != MobState.Alive ||
                HasComp<SleepingComponent>(uid) ||
                HasComp<RMCUnconsciousComponent>(uid) ||
                Transform(uid).MapID == MapId.Nullspace)
            {
                continue;
            }

            return uid;
        }

        return null;
    }

    private void UpdateAttackers(Entity<RMCHallucinatingComponent> ent, float frameTime)
    {
        var time = _timing.CurTime;
        for (var i = ent.Comp.Attackers.Count - 1; i >= 0; i--)
        {
            if (i >= ent.Comp.Attackers.Count)
                continue;

            var attacker = ent.Comp.Attackers[i];
            if (!TryComp(attacker.Event, out RMCHallucinationFakeAttackerComponent? settings))
            {
                RemoveAttacker(ent, attacker);
                continue;
            }

            MoveAttacker(ent, attacker, settings, frameTime);

            if (time < attacker.NextProcess)
                continue;

            attacker.NextProcess = time + settings.ProcessEvery;
            ProcessAttacker(ent, attacker, settings);
        }
    }

    private void MoveAttacker(Entity<RMCHallucinatingComponent> ent, RMCHallucinationAttacker attacker, RMCHallucinationFakeAttackerComponent settings, float frameTime)
    {
        if (attacker.RemoveAt != null ||
            frameTime <= 0 ||
            !TryGetLocalPosition(ent, attacker.Grid, out var victim) ||
            !HasComp<MapGridComponent>(attacker.Grid))
        {
            return;
        }

        var time = _timing.CurTime;
        var direction = Vector2.Zero;
        if (attacker.BackOffUntil is { } backOffUntil && time < backOffUntil)
        {
            var away = attacker.Position - victim;
            if (away.LengthSquared() > 0.0001f)
                direction = Vector2.Normalize(away);
        }
        else
        {
            attacker.BackOffUntil = null;
            if (ChebyshevDistance(attacker.Position, victim) > 1)
                direction = Vector2.Normalize(victim - attacker.Position);
        }

        var velocity = direction * settings.Speed;
        attacker.Position += velocity * frameTime;

        if (velocity != Vector2.Zero)
        {
            attacker.Direction = MathF.Abs(velocity.X) > MathF.Abs(velocity.Y)
                ? velocity.X > 0 ? Direction.East : Direction.West
                : velocity.Y > 0 ? Direction.North : Direction.South;

            attacker.StepProgress += settings.Speed * frameTime;
            if (attacker.StepProgress >= attacker.StepDistance)
            {
                attacker.StepProgress -= attacker.StepDistance;
                AttackerFootstep(ent, attacker, settings);
            }
        }

        var changed = Vector2.DistanceSquared(velocity, attacker.Velocity) > 0.01f;
        attacker.Velocity = velocity;
        if (!changed && (velocity == Vector2.Zero || time < attacker.NextSync))
            return;

        attacker.NextSync = time + settings.SyncEvery;
        SendToVictim(ent, new RMCHallucinationAttackerMoveEvent(
            attacker.Id,
            GetNetCoordinates(new EntityCoordinates(attacker.Grid, attacker.Position)),
            velocity,
            attacker.Direction));
    }

    private void AttackerFootstep(Entity<RMCHallucinatingComponent> ent, RMCHallucinationAttacker attacker, RMCHallucinationFakeAttackerComponent settings)
    {
        if (!TryComp(attacker.Grid, out MapGridComponent? grid))
            return;

        var coords = new EntityCoordinates(attacker.Grid, attacker.Position);
        var sound = attacker.FootstepSound;
        if (sound == null)
        {
            var indices = _map.TileIndicesFor(attacker.Grid, grid, coords);
            if (!_map.TryGetTileRef(attacker.Grid, grid, indices, out var tileRef))
                return;

            var tile = (ContentTileDefinition) _tileDefinitions[tileRef.Tile.TypeId];
            sound = attacker.HasShoes ? tile.FootstepSounds : tile.BarestepSounds;
        }

        if (sound == null)
            return;

        var audioParams = sound.Params
            .WithVolume(sound.Params.Volume + settings.FootstepVolume)
            .WithVariation(sound.Params.Variation ?? attacker.FootstepVariation);
        _audio.PlayStatic(sound, ent, coords, audioParams);
    }

    private void ProcessAttacker(Entity<RMCHallucinatingComponent> ent, RMCHallucinationAttacker attacker, RMCHallucinationFakeAttackerComponent settings)
    {
        var time = _timing.CurTime;
        if (attacker.RemoveAt is { } removeAt)
        {
            if (time >= removeAt)
                RemoveAttacker(ent, attacker);

            return;
        }

        if (time >= attacker.End || !TryGetLocalPosition(ent, attacker.Grid, out var victim))
        {
            RemoveAttacker(ent, attacker);
            return;
        }

        if (attacker.Health < 0)
        {
            attacker.RemoveAt = time + settings.Fade;
            SendToVictim(ent, new RMCHallucinationAttackerCollapseEvent(attacker.Id, settings.Fade));
            return;
        }

        if (time >= attacker.NextSpeak && Vector2.Distance(attacker.Position, victim) <= settings.SpeakRange)
        {
            attacker.NextSpeak = time + RandomTime(settings.SpeakMin, settings.SpeakMax);
            AttackerSay(ent, attacker, settings);
        }

        var inside = Vector2.Distance(attacker.Position, victim) < settings.CrossRange;
        if (inside && !attacker.VictimInside && _random.Prob(settings.StumbleChance))
            PopupOthers(ent, name => $"{name} stumbles around.", PopupType.SmallCaution);

        attacker.VictimInside = inside;

        if (!attacker.SkippedLastTurn && _random.Prob(settings.SkipTurnChance))
        {
            attacker.SkippedLastTurn = true;
            return;
        }

        attacker.SkippedLastTurn = false;

        if (ChebyshevDistance(attacker.Position, victim) > 1)
            return;

        if (_random.Prob(settings.HitChance))
            AttackerHit(ent, attacker, settings);

        if (_random.Prob(settings.BackOffChance))
            BackOff(settings, attacker, victim);
    }

    private void AttackerSay(Entity<RMCHallucinatingComponent> ent, RMCHallucinationAttacker attacker, RMCHallucinationFakeAttackerComponent settings)
    {
        if (Deleted(attacker.Clone) || settings.Lines.Count == 0)
            return;

        var message = string.Format(_random.Pick(settings.Lines), Name(ent));
        var verb = _chat.GetSpeechVerb(attacker.Clone, message);
        var wrapped = Loc.GetString(verb.Bold ? "chat-manager-entity-say-bold-wrap-message" : "chat-manager-entity-say-wrap-message",
            ("entityName", FormattedMessage.EscapeText(attacker.Name)),
            ("verb", Loc.GetString(_random.Pick(verb.SpeechVerbStrings))),
            ("fontType", verb.FontId),
            ("fontSize", verb.FontSize),
            ("message", FormattedMessage.EscapeText(message)));

        SendToVictim(ent, new RMCHallucinationSpeechEvent(attacker.Id, false, ChatChannel.Local, message, wrapped));
    }

    private void AttackerHit(Entity<RMCHallucinatingComponent> ent, RMCHallucinationAttacker attacker, RMCHallucinationFakeAttackerComponent settings)
    {
        var weapon = attacker.WeaponEntity is { } held && !TerminatingOrDeleted(held) ? GetNetEntity(held) : (NetEntity?) null;
        SendToVictim(ent, new RMCHallucinationAttackerSwingEvent(attacker.Id, weapon, attacker.Animation));

        if (attacker.Weapon != null)
        {
            _audio.PlayGlobal(settings.WeaponHitSound, ent);

            if (_random.Prob(settings.BlurChance))
                _oldStatus.TryAddStatusEffect<RMCBlindedComponent>(ent, settings.BlurStatus, settings.BlurDuration, false);
        }
        else
        {
            _audio.PlayGlobal(settings.PunchSound, ent);
        }

        if (_random.Prob(settings.BloodChance))
            TryFakeBlood(ent, attacker.Grid, settings);
    }

    private void TryFakeBlood(Entity<RMCHallucinatingComponent> ent, EntityUid grid, RMCHallucinationFakeAttackerComponent settings)
    {
        if (!TryComp(grid, out MapGridComponent? gridComp) || Transform(ent).GridUid != grid)
            return;

        var tile = _map.TileIndicesFor(grid, gridComp, Transform(ent).Coordinates);
        var time = _timing.CurTime;
        foreach (var blood in ent.Comp.FakeBlood)
        {
            if (time < blood.End && blood.Grid == grid && blood.Tile == tile)
                return;
        }

        ent.Comp.FakeBlood.Add(new RMCHallucinationFakeBlood { Grid = grid, Tile = tile, End = time + settings.BloodLifetime });
        SendRandomVisual(ent, settings.Blood, _map.GridTileToLocal(grid, gridComp, tile), settings.BloodLifetime);
    }

    private void BackOff(RMCHallucinationFakeAttackerComponent settings, RMCHallucinationAttacker attacker, Vector2 victim)
    {
        if (ChebyshevDistance(attacker.Position, victim) > 2 || settings.Speed <= 0)
            return;

        attacker.BackOffUntil = _timing.CurTime + TimeSpan.FromSeconds(1 / settings.Speed);
    }

    private void RemoveAttacker(Entity<RMCHallucinatingComponent> ent, RMCHallucinationAttacker attacker)
    {
        ent.Comp.Attackers.Remove(attacker);

        if (TryComp(ent, out ActorComponent? actor) &&
            !Deleted(attacker.Clone) &&
            !IsCloneInUse(ent.Comp, attacker.Clone))
        {
            _pvsOverride.RemoveSessionOverride(attacker.Clone, actor.PlayerSession);
        }

        SendToVictim(ent, new RMCHallucinationAttackerRemoveEvent(attacker.Id));
    }

    private static bool IsCloneInUse(RMCHallucinatingComponent hallucinating, EntityUid clone)
    {
        foreach (var other in hallucinating.Attackers)
        {
            if (other.Clone == clone)
                return true;
        }

        return false;
    }
}
