using System.Numerics;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Chat;
using Content.Shared._RMC14.Hallucination;
using Content.Shared._RMC14.Hallucination.Events;
using Content.Shared._RMC14.Light;
using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared.Alert;
using Content.Shared.Chat;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Mobs.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.StatusEffect;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Robust.Server.GameStates;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._RMC14.Hallucination;

public sealed partial class RMCHallucinationSystem : EntitySystem
{
    [Dependency] private readonly AlertsSystem _alerts = default!;
    [Dependency] private readonly SharedMarineAnnounceSystem _announce = default!;
    [Dependency] private readonly AreaSystem _area = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedChatSystem _chat = default!;
    [Dependency] private readonly IComponentFactory _compFactory = default!;
    [Dependency] private readonly ExamineSystemShared _examine = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly SharedRMCLightOutSystem _lightOut = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly SharedMeleeWeaponSystem _melee = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly MobThresholdSystem _mobThreshold = default!;
    [Dependency] private readonly StatusEffectsSystem _oldStatus = default!;
    [Dependency] private readonly RMCPlanetSystem _planet = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly PvsOverrideSystem _pvsOverride = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SharedRMCChatSystem _rmcChat = default!;
    [Dependency] private readonly SharedStatusEffectsSystem _status = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly TagSystem _tag = default!;
    [Dependency] private readonly ThrowingSystem _throwing = default!;
    [Dependency] private readonly ITileDefinitionManager _tileDefinitions = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly TurfSystem _turf = default!;
    [Dependency] private readonly SharedXenoWeedsSystem _xenoWeeds = default!;

    private static readonly EntProtoId HallucinationStatus = "RMCStatusEffectHallucination";
    private static readonly TimeSpan IdleTickEvery = TimeSpan.FromSeconds(2);

    private const float ViewRange = 7;
    private const float BlockCheckRadius = 0.3f;

    private readonly HashSet<Entity<HumanoidAppearanceComponent>> _humanoids = new();
    private readonly List<EntityUid> _candidates = new();
    private readonly List<string> _expiredCooldowns = new();
    private readonly Dictionary<EntProtoId, EntityUid> _singletons = new();
    private readonly List<TileRef> _floorTiles = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<RMCHallucinationStatusEffectComponent, StatusEffectAppliedEvent>(OnStatusApplied);
        SubscribeLocalEvent<RMCHallucinationStatusEffectComponent, StatusEffectRemovedEvent>(OnStatusRemoved);

        SubscribeLocalEvent<RMCHallucinatingComponent, ComponentShutdown>(OnHallucinatingShutdown);
        SubscribeLocalEvent<RMCHallucinatingComponent, EntityUnpausedEvent>(OnHallucinatingUnpaused);

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);

        SubscribeLocalEvent<RMCHallucinationStrangeSoundComponent, RMCHallucinateEvent>(OnStrangeSound);

        InitializeAttacker();
        InitializeBodies();
        InitializeComms();
        InitializeDanger();
        InitializeHud();
        InitializeXeno();
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _singletons.Clear();
        _attackerClones.Clear();
        _attackerClonesRefreshAt = TimeSpan.Zero;
    }

    private void OnStrangeSound(Entity<RMCHallucinationStrangeSoundComponent> ent, ref RMCHallucinateEvent args)
    {
        if (ent.Comp.Sounds.Count == 0)
            return;

        var victim = args.Victim;
        var sound = _random.Pick(ent.Comp.Sounds);
        var coords = OffsetFromVictim(victim, ent.Comp.DistanceMin, ent.Comp.DistanceMax);
        PlayToVictim(victim, sound.Sound, coords);

        if (sound.Twice)
        {
            var delay = RandomTime(ent.Comp.SecondSoundMin, ent.Comp.SecondSoundMax);
            AddStep(victim, delay, new RMCHallucinationStep { Sound = sound.Sound, Coordinates = coords });
        }

        args.Handled = true;
    }

    private void OnStatusApplied(Entity<RMCHallucinationStatusEffectComponent> ent, ref StatusEffectAppliedEvent args)
    {
        if (!HasComp<HumanoidAppearanceComponent>(args.Target))
            return;

        var hallucinating = EnsureComp<RMCHallucinatingComponent>(args.Target);
        hallucinating.NextTick = _timing.CurTime + ent.Comp.TickEvery;
    }

    private void OnStatusRemoved(Entity<RMCHallucinationStatusEffectComponent> ent, ref StatusEffectRemovedEvent args)
    {
        if (!TryComp(args.Target, out RMCHallucinatingComponent? hallucinating))
            return;

        hallucinating.NextEvent = null;
        hallucinating.NextSound = null;

        var target = (args.Target, hallucinating);
        PruneExpired(target);
        if (IsIdle(target))
            RemCompDeferred<RMCHallucinatingComponent>(args.Target);
    }

    private void OnHallucinatingUnpaused(Entity<RMCHallucinatingComponent> ent, ref EntityUnpausedEvent args)
    {
        ent.Comp.Offset(args.PausedTime);
    }

    private void OnHallucinatingShutdown(Entity<RMCHallucinatingComponent> ent, ref ComponentShutdown args)
    {
        for (var i = ent.Comp.Attackers.Count - 1; i >= 0; i--)
        {
            RemoveAttacker(ent, ent.Comp.Attackers[i]);
        }

        if (ent.Comp.Parasite != null)
            EndFakeParasite(ent);

        if (ent.Comp.FakeHud != null && !TerminatingOrDeleted(ent))
            EndFakeHud(ent);
    }

    public override void Update(float frameTime)
    {
        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<RMCHallucinatingComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            var ent = (uid, comp);

            for (var i = comp.Steps.Count - 1; i >= 0; i--)
            {
                var step = comp.Steps[i];
                if (time < step.At)
                    continue;

                comp.Steps.RemoveAt(i);
                RunStep(ent, step);
            }

            if (comp.FakeHud is { } hud && time >= hud.End)
                EndFakeHud(ent);

            UpdateAttackers(ent, frameTime);

            if (comp.NextEvent is { } next && time >= next)
            {
                comp.NextEvent = null;
                DoHallucination(ent);
            }

            if (comp.NextSound is { } nextSound && time >= nextSound)
            {
                comp.NextSound = null;
                if (HasComp<ActorComponent>(uid) && GetStatus(uid) is { } status)
                    TryHallucinationEvent(ent, status.StrangeSound);
            }

            UpdateFakeInfection(ent);
            UpdateFakeBodies(ent);
            UpdateFakeParasite(ent, frameTime);
            UpdateFakeQueen(ent);
            UpdateFakeBlips(ent);

            if (time >= comp.NextTick)
                Tick(ent);
        }
    }

    private void Tick(Entity<RMCHallucinatingComponent> ent)
    {
        var time = _timing.CurTime;
        var remaining = GetRemaining(ent, out var status);
        ent.Comp.NextTick = time + (status?.TickEvery ?? IdleTickEvery);

        PruneExpired(ent);
        if (remaining <= 0 && IsIdle(ent))
        {
            RemCompDeferred<RMCHallucinatingComponent>(ent);
            return;
        }

        if (_mobState.IsDead(ent) || status == null || remaining <= 0 || remaining < status.EventThreshold)
            return;

        if (remaining >= status.FakeAttackMinRemaining && _random.Prob(status.FakeAttackChance))
            TryHallucinationEvent(ent, status.FakeAttack);

        ent.Comp.NextEvent ??= time + GetEventDelay(status, remaining);
        ent.Comp.NextSound ??= time + RandomTime(status.SoundDelayMin, status.SoundDelayMax) / (remaining / status.SoundDelayScale);
    }

    private TimeSpan GetEventDelay(RMCHallucinationStatusEffectComponent status, float remaining)
    {
        var intensity = MathF.Pow(remaining / status.EventDelayScale, status.EventDelayExponent);
        var delay = RandomTime(status.EventDelayMin, status.EventDelayMax) / intensity;
        if (delay < status.EventDelayFloor)
            return status.EventDelayFloor;

        return delay > status.EventDelayCeiling ? status.EventDelayCeiling : delay;
    }

    private void PruneExpired(Entity<RMCHallucinatingComponent> ent)
    {
        var time = _timing.CurTime;
        _expiredCooldowns.Clear();
        foreach (var (key, end) in ent.Comp.Cooldowns)
        {
            if (time >= end)
                _expiredCooldowns.Add(key);
        }

        foreach (var key in _expiredCooldowns)
        {
            ent.Comp.Cooldowns.Remove(key);
        }

        for (var i = ent.Comp.FakeBlood.Count - 1; i >= 0; i--)
        {
            if (time >= ent.Comp.FakeBlood[i].End)
                ent.Comp.FakeBlood.RemoveAt(i);
        }
    }

    private static bool IsIdle(Entity<RMCHallucinatingComponent> ent)
    {
        var comp = ent.Comp;
        return comp.FakeHud == null &&
               comp.Attackers.Count == 0 &&
               comp.FakeBodies.Count == 0 &&
               comp.Steps.Count == 0 &&
               comp.Parasite == null &&
               comp.Queen == null &&
               comp.Infection == null &&
               comp.Blips == null &&
               comp.Cooldowns.Count == 0;
    }

    private RMCHallucinationStatusEffectComponent? GetStatus(EntityUid uid)
    {
        GetRemaining(uid, out var status);
        return status;
    }

    private float GetRemaining(EntityUid uid, out RMCHallucinationStatusEffectComponent? status)
    {
        status = null;
        if (!TryComp(uid, out StatusEffectContainerComponent? container) ||
            !_status.TryGetTime(uid, HallucinationStatus, out var time, container))
        {
            return 0;
        }

        TryComp(time.EffectEnt, out status);
        if (time.EndEffectTime is not { } end)
            return status?.InfiniteRemaining ?? 0;

        return (float) (end - _timing.CurTime).TotalSeconds;
    }

    private void DoHallucination(Entity<RMCHallucinatingComponent> ent)
    {
        if (!HasComp<ActorComponent>(ent))
            return;

        var remaining = GetRemaining(ent, out var status);
        if (status == null)
            return;

        for (var i = 0; i < status.MaxEventRolls; i++)
        {
            if (PickEvent(ent, status, remaining) is not { } hallucination)
                return;

            if (!TryHallucinationEvent(ent, hallucination))
                continue;

            var recent = ent.Comp.RecentEvents;
            recent.Insert(0, hallucination);
            if (recent.Count > status.RecentEventMemory)
                recent.RemoveRange(status.RecentEventMemory, recent.Count - status.RecentEventMemory);

            return;
        }
    }

    private EntProtoId? PickEvent(Entity<RMCHallucinatingComponent> ent, RMCHallucinationStatusEffectComponent status, float remaining)
    {
        var total = 0f;
        foreach (var entry in status.Events)
        {
            total += GetEventWeight(ent, status, entry, remaining);
        }

        if (total <= 0)
            return null;

        var roll = _random.NextFloat(total);
        foreach (var entry in status.Events)
        {
            var weight = GetEventWeight(ent, status, entry, remaining);
            if (weight <= 0)
                continue;

            roll -= weight;
            if (roll < 0)
                return entry.Event;
        }

        return null;
    }

    private static float GetEventWeight(Entity<RMCHallucinatingComponent> ent, RMCHallucinationStatusEffectComponent status, RMCHallucinationEventWeight entry, float remaining)
    {
        if (remaining < entry.MinRemaining)
            return 0;

        var weight = (float) entry.Weight;
        foreach (var recent in ent.Comp.RecentEvents)
        {
            if (recent == entry.Event)
                weight *= status.RepeatWeightMultiplier;
        }

        return weight;
    }

    public bool ForceEvent(EntityUid uid, EntProtoId hallucination)
    {
        var comp = EnsureComp<RMCHallucinatingComponent>(uid);
        comp.Cooldowns.Clear();
        return TryHallucinationEvent((uid, comp), hallucination);
    }

    private bool TryHallucinationEvent(Entity<RMCHallucinatingComponent> ent, EntProtoId hallucination)
    {
        if (GetSingleton(hallucination) is not { } singleton)
            return false;

        var key = CompOrNull<RMCHallucinationEventComponent>(singleton)?.CooldownGroup ?? hallucination.Id;
        var ev = new RMCHallucinateEvent(ent, key);
        RaiseLocalEvent(singleton, ref ev);
        return ev.Handled;
    }

    private EntityUid? GetSingleton(EntProtoId hallucination)
    {
        if (!_prototypes.HasIndex(hallucination))
            return null;

        if (!_singletons.TryGetValue(hallucination, out var singleton) || TerminatingOrDeleted(singleton))
        {
            singleton = Spawn(hallucination, MapCoordinates.Nullspace);
            _singletons[hallucination] = singleton;
        }

        return singleton;
    }

    private bool OnCooldown(in RMCHallucinateEvent args)
    {
        return args.Victim.Comp.Cooldowns.TryGetValue(args.CooldownKey, out var end) && _timing.CurTime < end;
    }

    private void StartCooldown(in RMCHallucinateEvent args, TimeSpan duration)
    {
        args.Victim.Comp.Cooldowns[args.CooldownKey] = _timing.CurTime + duration;
    }

    private void AddStep(Entity<RMCHallucinatingComponent> ent, TimeSpan delay, RMCHallucinationStep step)
    {
        step.At = _timing.CurTime + delay;
        ent.Comp.Steps.Add(step);
    }

    private void RunStep(Entity<RMCHallucinatingComponent> ent, RMCHallucinationStep step)
    {
        var coords = step.Coordinates is { } stepCoords && stepCoords.IsValid(EntityManager) ? stepCoords : (EntityCoordinates?) null;
        if (step.Coordinates != null && coords == null)
            return;

        if (step.Sound != null)
            PlayToVictim(ent, step.Sound, coords);

        if (step.Message != null && TryComp(ent, out ActorComponent? actor))
            _rmcChat.ChatMessageToOne(ChatChannel.Radio, step.Message, step.Message, default, false, actor.PlayerSession.Channel);

        if (coords is not { } at)
            return;

        if (step.Warning is { } warning)
            FakeWarning(ent, at, warning, step.WarningAbove ?? warning, step.WarningChat);

        if (step.Visuals is not { } visuals)
            return;

        var netCoords = GetNetCoordinates(at);
        foreach (var visual in visuals)
        {
            SendToVictim(ent, new RMCHallucinationVisualEvent(visual.Prototype, null, netCoords, visual.Duration));
        }
    }

    private void FakeWarning(EntityUid victim, EntityCoordinates coordinates, LocId warning, LocId warningAbove, bool chat)
    {
        var distanceVec = _transform.ToMapCoordinates(coordinates).Position - _transform.GetMapCoordinates(victim).Position;
        var msg = distanceVec.Length() < 1
            ? Loc.GetString(warningAbove)
            : Loc.GetString(warning, ("direction", distanceVec.GetDir().ToString().ToUpperInvariant()));

        _popup.PopupEntity(msg, victim, victim, PopupType.LargeCaution);

        if (!chat || !TryComp(victim, out ActorComponent? actor))
            return;

        msg = $"[bold][font size=24][color=red]\n{msg}\n[/color][/font][/bold]";
        _rmcChat.ChatMessageToOne(ChatChannel.Radio, msg, msg, default, false, actor.PlayerSession.Channel);
    }

    private EntityCoordinates OffsetFromVictim(EntityUid victim, float minDistance, float maxDistance)
    {
        var offset = _random.NextAngle().ToVec() * _random.NextFloat(minDistance, maxDistance);
        return _transform.GetMoverCoordinates(victim).Offset(offset);
    }

    private void PlayToVictim(EntityUid victim, SoundSpecifier sound, EntityCoordinates? coordinates)
    {
        if (coordinates is { } coords && coords.IsValid(EntityManager))
            _audio.PlayStatic(sound, victim, coords);
        else
            _audio.PlayGlobal(sound, victim);
    }

    private void SendRandomVisual(EntityUid victim, RMCHallucinationRandomVisual visual, EntityCoordinates coordinates, TimeSpan duration)
    {
        var state = visual.States.Count > 0 ? _random.Pick(visual.States) : null;
        SendToVictim(victim, new RMCHallucinationVisualEvent(visual.Prototype, state, GetNetCoordinates(coordinates), duration));
    }

    private bool TryPickFloorInView(EntityUid uid, out EntityCoordinates coords, float minDistance = 0)
    {
        coords = default;
        var xform = Transform(uid);
        if (xform.GridUid is not { } grid ||
            !TryComp(grid, out MapGridComponent? gridComp) ||
            !TryGetLocalPosition(uid, grid, out var victimPosition))
        {
            return false;
        }

        var center = _transform.GetWorldPosition(xform);
        var box = Box2.CenteredAround(center, new Vector2(ViewRange * 2 + 1, ViewRange * 2 + 1));

        _floorTiles.Clear();
        foreach (var tile in _map.GetTilesIntersecting(grid, gridComp, box))
        {
            if (_turf.IsSpace(tile))
                continue;

            if (minDistance > 0 && (_map.GridTileToLocal(grid, gridComp, tile.GridIndices).Position - victimPosition).Length() < minDistance)
                continue;

            _floorTiles.Add(tile);
        }

        _random.Shuffle(_floorTiles);
        foreach (var tile in _floorTiles)
        {
            if (_turf.IsTileBlocked(tile, CollisionGroup.Impassable))
                continue;

            var tileCoords = _map.GridTileToLocal(grid, gridComp, tile.GridIndices);
            if (!_examine.InRangeUnOccluded(uid, tileCoords, ViewRange + 1))
                continue;

            coords = tileCoords;
            return true;
        }

        return false;
    }

    private bool IsBlocked(Entity<MapGridComponent> grid, Vector2 position, Vector2 delta)
    {
        var edge = position + delta + Vector2.Normalize(delta) * BlockCheckRadius;
        var indices = _map.TileIndicesFor(grid, grid.Comp, new EntityCoordinates(grid, edge));
        return !_map.TryGetTileRef(grid, grid.Comp, indices, out var tileRef) ||
               _turf.IsSpace(tileRef) ||
               _turf.IsTileBlocked(tileRef, CollisionGroup.Impassable);
    }

    private bool TryGetLocalPosition(EntityUid uid, EntityUid grid, out Vector2 position)
    {
        position = default;
        if (Transform(uid).GridUid != grid)
            return false;

        position = Vector2.Transform(_transform.GetWorldPosition(uid), _transform.GetInvWorldMatrix(grid));
        return true;
    }

    private static float ChebyshevDistance(Vector2 a, Vector2 b)
    {
        return MathF.Max(MathF.Abs(a.X - b.X), MathF.Abs(a.Y - b.Y));
    }

    private TimeSpan RandomTime(float min, float max)
    {
        return TimeSpan.FromSeconds(_random.NextFloat(min, max));
    }

    private TimeSpan RandomTime(TimeSpan min, TimeSpan max)
    {
        return RandomTime((float) min.TotalSeconds, (float) max.TotalSeconds);
    }

    private void PopupOthers(EntityUid victim, Func<string, string> message, PopupType type)
    {
        foreach (var session in Filter.PvsExcept(victim).Recipients)
        {
            if (session.AttachedEntity is not { } viewer)
                continue;

            _popup.PopupEntity(message(Identity.Name(victim, EntityManager, viewer)), victim, viewer, type);
        }
    }

    private void ShowMessage(EntityUid victim, string message)
    {
        _rmcChat.ChatMessageToOne($"[color=red][bold]{message}[/bold][/color]", victim);
    }

    private void SendToVictim(EntityUid victim, EntityEventArgs ev)
    {
        if (TryComp(victim, out ActorComponent? actor))
            RaiseNetworkEvent(ev, actor.PlayerSession);
    }
}
