using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Banish;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.JoinXeno;
using Content.Shared._RMC14.Xenonids.Maturing;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared.Coordinates;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.StatusEffect;
using Robust.Shared.Collections;
using Robust.Shared.Player;

namespace Content.Server._RMC14.Rules.DistressSignal;

public sealed partial class CMDistressSignalRuleSystem
{
    private const int HijackCameraShakeIntensity = 10;
    private const int HijackCameraShakeDuration = 2;

    private void OnDropshipLandedOnPlanet(ref DropshipLandedOnPlanetEvent ev)
    {
        var rule = TryGetActiveRuleEntity();
        if (rule == null || rule.Value.Comp.MarinesLanded)
            return;

        rule.Value.Comp.MarinesLanded = true;
        Dirty(rule.Value);

        var landedEv = new MarinesLandedChangedEvent(true);
        RaiseLocalEvent(ref landedEv);
    }

    /// <summary>
    /// Handles the launch of a dropship hijack: destroys xeno structures on the planet,
    /// evacuates living xenos to the dropship, and calculates xeno surge based on marine weights.
    /// </summary>
    private void OnDropshipHijackLaunched(ref DropshipHijackLaunchedEvent ev)
    {
        var hiveStructures = EntityQueryEnumerator<HiveConstructionLimitedComponent, TransformComponent>();
        while (hiveStructures.MoveNext(out var id, out _, out var xform))
        {
            EnsureComp<HiveConstructionSuppressAnnouncementsComponent>(id);

            if (xform.ParentUid != ev.Dropship && _rmcPlanet.IsOnPlanet(id.ToCoordinates()))
                _destruction.DestroyEntity(id);
        }

        var xenoLimitedStructures = EntityQueryEnumerator<XenoSecretionLimitedComponent, TransformComponent>();
        while (xenoLimitedStructures.MoveNext(out var id, out _, out var xform))
        {
            EnsureComp<HiveConstructionSuppressAnnouncementsComponent>(id);

            if (xform.ParentUid != ev.Dropship && _rmcPlanet.IsOnPlanet(id.ToCoordinates()))
                _destruction.DestroyEntity(id);
        }

        var mainHiveId = TryGetActiveRule()?.Hive;
        var xenos = EntityQueryEnumerator<XenoComponent, MobStateComponent, TransformComponent>();
        var xenoAmount = 0;
        var larva = 0;
        while (xenos.MoveNext(out var xeno, out var comp, out _, out var transformComp))
        {
            if (_mobState.IsDead(xeno))
                continue;

            if (transformComp.ParentUid != ev.Dropship && _rmcPlanet.IsOnPlanet(xeno.ToCoordinates()))
            {
                if (_containers.TryGetOuterContainer(xeno, transformComp, out var outerContainer) &&
                    outerContainer.Owner == ev.Dropship)
                {
                    continue;
                }

                if (TryComp(xeno, out XenoBanishComponent? banished)
                    && (banished.OriginalHive == mainHiveId || mainHiveId == null))
                {
                    // xenos banished from the main hive just die. their death gives the hive a larva,
                    // and they do not get a respawn.
                    _mobState.ChangeMobState(xeno, Shared.Mobs.MobState.Dead);
                    continue;
                }

                if (mainHiveId != null && !_hive.IsMember(xeno, mainHiveId))
                    continue;

                if (comp.ContributesToVictory)
                    larva++;

                RemComp<CanBeLarvaQueuedComponent>(xeno);

                //Ghost player and send message
                if (TryComp(xeno, out ActorComponent? actor))
                {
                    var session = actor.PlayerSession;
                    Entity<MindComponent> mind;

                    if (_mind.TryGetMind(session, out var mindId, out var mindComp))
                        mind = (mindId, mindComp);
                    else
                        mind = _mind.CreateMind(session.UserId);

                    var ghost = _ghost.SpawnGhost((mind.Owner, mind.Comp), xeno);
                    if (ghost != null)
                        EnsureComp<JoinXenoCooldownIgnoreComponent>(ghost.Value);

                    var origin = _transform.GetMoverCoordinates(xeno);
                    _popup.PopupCoordinates(Loc.GetString("rmc-xeno-hibernation"), origin, Filter.SinglePlayer(session), true, PopupType.MediumXeno);

                    if (comp.CountedInSlots && _hive.GetHive(xeno) is { } hive)
                        _larvaQueue.AddToLarvaQueueFront(hive, session.UserId);
                }

                QueueDel(xeno);
            }
            else
                xenoAmount++;
        }

        var queens = EntityQueryEnumerator<XenoMaturingComponent, MobStateComponent>();
        while (queens.MoveNext(out var queen, out var maturing, out _))
        {
            if (_mobState.IsDead(queen))
                continue;

            if (mainHiveId != null && !_hive.IsMember(queen, mainHiveId))
                continue;

            _maturing.Mature((queen, maturing));
        }

        //Surge
        var shipQuery = EntityQueryEnumerator<MarineComponent, MobStateComponent, InfectableComponent, TransformComponent>();

        float totalHostWeights = 0;
        while (shipQuery.MoveNext(out var marine, out _, out _, out _, out var transformComp))
        {
            if (_mobState.IsDead(marine) || !_almayerMaps.Contains(transformComp.MapID))
                continue;

            if (!TryComp<MindContainerComponent>(marine, out var mindContainer))
                continue;

            if (!TryComp<MindComponent>(mindContainer.Mind, out var mind))
                continue;

            foreach (var roleId in mind.MindRoles)
            {
                if (!TryComp<MindRoleComponent>(roleId, out var mindRole))
                    continue;

                if (mindRole.JobPrototype == null || !_prototypes.TryIndex(mindRole.JobPrototype, out var proto))
                    continue;

                totalHostWeights += proto.RoleWeight;
            }
        }

        var surgeAmount = Math.Max((int)Math.Ceiling(totalHostWeights * _hijackShipWeight) - xenoAmount, _hijackMinBurrowed);
        var rule = TryGetActiveRule();
        if (rule == null)
            return;

        var hiveComp = EnsureComp<HiveComponent>(rule.Hive);
        _hive.ChangeBurrowedLarva((rule.Hive, hiveComp), larva);
        _hive.ResetHiveCoreCooldown((rule.Hive, hiveComp));
        var surge = EnsureComp<HijackBurrowedSurgeComponent>(rule.Hive);
        surge.PooledLarva = surgeAmount;
    }

    /// <summary>
    /// Handles the dropship landing after hijack: plays the hijack song, shakes cameras,
    /// and paralyzes all marines on the Almayer.
    /// </summary>
    private void OnDropshipHijackLanded(ref DropshipHijackLandedEvent ev)
    {
        var rule = TryGetActiveRule();
        if (rule == null)
            return;

        var time = Timing.CurTime;
        if (!rule.HijackSongPlayed)
        {
            var wasEndgame = IsDistressEndgameActive();
            rule.HijackSongPlayed = true;
            var song = _audio.PlayGlobal(rule.HijackSong, Filter.Broadcast(), true);
            if (song?.Entity is { } songEnt)
                EnsureComp<RMCHijackSongComponent>(songEnt);

            rule.ForceEndAt = time + _forceEndHijackTime;
            RaiseEndgameChanged(wasEndgame);
        }

        var didCameraShake = false;
        var warshipQuery = EntityQueryEnumerator<AlmayerComponent, TransformComponent>();
        while (warshipQuery.MoveNext(out var uid, out _, out var xform)) // Stun everyone on the Almayer
        {
            if (!didCameraShake)
            {
                var map = _transform.GetMapId(uid);
                var sameMap = Filter.BroadcastMap(map);
                _rmcCameraShake.ShakeCamera(sameMap, HijackCameraShakeIntensity, HijackCameraShakeDuration);
                didCameraShake = true;
            }

            StunAllEntitiesOnAlmayer(xform);
        }
    }

    /// <summary>
    /// Stuns all non-xeno on the Almayer.
    /// </summary>
    private void StunAllEntitiesOnAlmayer(TransformComponent xform)
    {
        // Get enumeration exceptions from people dropping things if we just paralyze as we go
        var toKnock = new ValueList<EntityUid>();
        GetAllEntitiesOnAlmayer(xform, ref toKnock);

        foreach (var child in toKnock)
        {
            if (!TryComp<StatusEffectsComponent>(child, out var status))
                continue;

            _stuns.TryParalyze(child, _hijackStunTime, true, status);
        }
    }

    /// <summary>
    /// Gets all non-xeno on the Almayer.
    /// </summary>
    private void GetAllEntitiesOnAlmayer(TransformComponent xform, ref ValueList<EntityUid> reference)
    {
        // Not recursive because probably not necessary? If we need it to be that's why this method is separate.
        var childEnumerator = xform.ChildEnumerator;
        while (childEnumerator.MoveNext(out var child))
        {
            if (HasComp<XenoComponent>(child))
                continue;

            reference.Add(child);
        }
    }
}
