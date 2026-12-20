using Content.Shared._RMC14.Armor;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Chemistry;
using Content.Shared._RMC14.Chemistry.Reagent;
using Content.Shared._RMC14.Emote;
using Content.Shared._RMC14.Explosion;
using Content.Shared._RMC14.Map;
using Content.Shared._RMC14.OnCollide;
using Content.Shared._RMC14.Vehicle;
using Content.Shared._RMC14.Weapons.Melee;
using Content.Shared._RMC14.Weapons.Ranged.Flamer;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared.Alert;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Coordinates;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.Directions;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Maps;
using Content.Shared.Paper;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Tag;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.Atmos;

public abstract partial class SharedRMCFlammableSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private CMArmorSystem _armor = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedRMCEmoteSystem _emote = default!;
    [Dependency] private EntityLookupSystem _entityLookup = default!;
    [Dependency] private EntityWhitelistSystem _entityWhitelist = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedOnCollideSystem _onCollide = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private XenoPlasmaSystem _plasma = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private RMCMapSystem _rmcMap = default!;
    [Dependency] private SharedRMCMeleeWeaponSystem _rmcMelee = default!;
    [Dependency] private RMCReagentSystem _rmcReagent = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainer = default!;
    [Dependency] private TagSystem _tag = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const float StandingFireLookupRadius = 0.35f;

    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";
    private static readonly ProtoId<TagPrototype> StructureTag = "Structure";
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly ProtoId<DamageTypePrototype> HeatDamage = "Heat";

    private int _whiteFireIntensity;

    private EntityQuery<BlockTileFireComponent> _blockTileFireQuery;
    private EntityQuery<DamageableComponent> _damageableQuery;
    private EntityQuery<DoorComponent> _doorQuery;
    private EntityQuery<FlammableComponent> _flammableQuery;
    private EntityQuery<RMCIgniteOnCollideComponent> _igniteOnCollideQuery;
    private EntityQuery<ProjectileComponent> _projectileQuery;
    private EntityQuery<TileFireComponent> _tileFireQuery;
    private EntityQuery<InventoryComponent> _inventoryQuery;
    private EntityQuery<VehicleRideSurfaceRiderComponent> _vehicleRiderQuery;

    private readonly HashSet<EntityUid> _steppingContacts = new();
    private readonly HashSet<Entity<RMCIgniteOnCollideComponent>> _nearbyFires = new();

    public override void Initialize()
    {
        Subs.CVar(_config, RMCCVars.RMCChemWhiteFireIntensity, v => _whiteFireIntensity = v, true);

        _blockTileFireQuery = GetEntityQuery<BlockTileFireComponent>();
        _damageableQuery = GetEntityQuery<DamageableComponent>();
        _doorQuery = GetEntityQuery<DoorComponent>();
        _flammableQuery = GetEntityQuery<FlammableComponent>();
        _igniteOnCollideQuery = GetEntityQuery<RMCIgniteOnCollideComponent>();
        _projectileQuery = GetEntityQuery<ProjectileComponent>();
        _tileFireQuery = GetEntityQuery<TileFireComponent>();
        _inventoryQuery = GetEntityQuery<InventoryComponent>();
        _vehicleRiderQuery = GetEntityQuery<VehicleRideSurfaceRiderComponent>();

        SubscribeLocalEvent<IgniteOnProjectileHitComponent, ProjectileHitEvent>(OnIgniteOnProjectileHit);

        SubscribeLocalEvent<TileFireComponent, MapInitEvent>(OnTileFireMapInit);
        SubscribeLocalEvent<TileFireComponent, VaporHitEvent>(OnTileFireVaporHit);
        SubscribeLocalEvent<TileFireComponent, InteractHandEvent>(OnTileFireInteractHand, before: new [] {typeof(InteractionPopupSystem), typeof(DamagePopupSystem)});
        SubscribeLocalEvent<TileFireComponent, PreventCollideEvent>(OnTileFirePreventCollide);

        SubscribeLocalEvent<CraftsIntoMolotovComponent, ExaminedEvent>(OnCraftsIntoMolotovExamined);
        SubscribeLocalEvent<CraftsIntoMolotovComponent, InteractUsingEvent>(OnCraftsIntoMolotovInteractUsing);
        SubscribeLocalEvent<CraftsIntoMolotovComponent, CraftMolotovDoAfterEvent>(OnCraftsIntoMolotovDoAfter);

        SubscribeLocalEvent<TileFireOnTriggerComponent, RMCTriggerEvent>(OnTileFireTriggered);
        SubscribeLocalEvent<TileFireOnTriggerComponent, CMExplosiveTriggeredEvent>(OnTileFireOnTriggerExplosive);

        SubscribeLocalEvent<DirectionalTileFireOnTriggerComponent, RMCTriggerEvent>(OnDirectionTileFireTriggered);

        SubscribeLocalEvent<RMCIgniteOnCollideComponent, StartCollideEvent>(OnIgniteCollide);
        SubscribeLocalEvent<RMCIgniteOnCollideComponent, DamageCollideEvent>(OnIgniteDamageCollide);

        SubscribeLocalEvent<SteppingOnFireComponent, CMGetArmorEvent>(OnSteppingOnFireGetArmor);
        SubscribeLocalEvent<SteppingOnFireComponent, ComponentRemove>(OnSteppingOnFireRemoved);

        SubscribeLocalEvent<CanBeFirePattedComponent, InteractHandEvent>(OnCanBeFirePattedInteractHand, before: new [] {typeof(InteractionPopupSystem), typeof(DamagePopupSystem)});

        SubscribeLocalEvent<FlammableComponent, IgnitedEvent>(OnFlammableIgnite);
        SubscribeLocalEvent<FlammableComponent, RMCExtinguishedEvent>(OnFlammableExtinguished);

        SubscribeLocalEvent<PlasmaFrenzyComponent, IgnitedEvent>(OnPlasmaFrenzyIgnite);

        SubscribeLocalEvent<RMCImmuneToIgnitionComponent, GetIgnitionImmunityEvent>(OnGetIgnitionImmunity);
        SubscribeLocalEvent<RMCImmuneToIgnitionComponent, InventoryRelayedEvent<GetIgnitionImmunityEvent>>(OnGetIgnitionEquipmentImmunity);
        SubscribeLocalEvent<RMCImmuneToIgnitionComponent, ExaminedEvent>(OnIgnitionImmunityExamined);

        SubscribeLocalEvent<RMCImmuneToFireTileDamageComponent, RMCGetFireImmunityEvent>(OnImmuneToTileFireGet);
        SubscribeLocalEvent<RMCImmuneToFireTileDamageComponent, ExaminedEvent>(OnImmuneToTileFireExamined);

        SubscribeLocalEvent<RMCFireArmorDebuffModifierComponent, ExaminedEvent>(OnFireArmorDebuffModifierExamined);
    }

    private void OnIgniteOnProjectileHit(Entity<IgniteOnProjectileHitComponent> ent, ref ProjectileHitEvent args)
    {
        if (!CanBeIgnited(args.Target, ent, ent.Comp.Intensity))
            return;

        ChangeBurnColor(args.Target, ent.Comp.BurnColor);
        Ignite(args.Target, ent.Comp.Intensity, ent.Comp.Duration, ent.Comp.Duration, false);
    }

    private void OnTileFireMapInit(Entity<TileFireComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.SpawnedAt = _timing.CurTime;
        Dirty(ent);
    }

    private void OnTileFireVaporHit(Entity<TileFireComponent> ent, ref VaporHitEvent args)
    {
        if (_net.IsClient)
            return;

        var water = false;
        foreach (var container in args.Solution.Comp.Containers)
        {
            if (!_solutionContainer.TryGetSolution(args.Solution.Owner, container, out _, out var solution))
                continue;

            if (solution.ContainsPrototype(WaterReagent))
            {
                water = true;
                break;
            }
        }

        if (!water)
            return;

        if (ent.Comp.ExtinguishInstantly)
        {
            QueueDel(ent);
            return;
        }

        ent.Comp.Duration -= TimeSpan.FromSeconds(args.Power);
        Dirty(ent);
    }

    private void OnTileFireInteractHand(Entity<TileFireComponent> ent, ref InteractHandEvent args)
    {
        var user = args.User;
        if (!TryComp(user, out TileFirePatterComponent? patter))
            return;

        var time = _timing.CurTime;
        if (time < patter.Last + patter.Cooldown)
            return;

        patter.Last = time;
        Dirty(user, patter);

        ent.Comp.Duration -= patter.RemoveDuration * ent.Comp.PatExtinguishMultiplier;
        Dirty(ent);

        _rmcMelee.DoLunge(user, ent);
        _audio.PlayPredicted(patter.Sound, user, user, AudioParams.Default.WithVolume(-8).WithVariation(0.05f));
    }

    private void OnTileFirePreventCollide(Entity<TileFireComponent> ent, ref PreventCollideEvent args)
    {
        if (args.Cancelled)
            return;

        if (_projectileQuery.HasComp(args.OtherEntity) ||
            _tileFireQuery.HasComp(args.OtherEntity))
        {
            args.Cancelled = true;
        }
    }

    private void OnCraftsIntoMolotovExamined(Entity<CraftsIntoMolotovComponent> ent, ref ExaminedEvent args)
    {
        if (!CanCraftMolotovPopup(ent, args.Examiner, false, out _, out _, out _))
            return;

        using (args.PushGroup(nameof(CraftsIntoMolotovComponent)))
        {
            args.PushMarkup("[color=cyan]You can turn this into a molotov with a piece of paper![/color]");
        }
    }

    private void OnCraftsIntoMolotovInteractUsing(Entity<CraftsIntoMolotovComponent> ent, ref InteractUsingEvent args)
    {
        if (!HasComp<PaperComponent>(args.Used))
            return;

        if (!CanCraftMolotovPopup(ent, args.User, true, out _, out _, out _))
            return;

        var ev = new CraftMolotovDoAfterEvent();
        var doAfter = new DoAfterArgs(EntityManager, args.User, ent.Comp.Delay, ev, ent, ent, args.Used)
        {
            BreakOnMove = true,
        };
        _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnCraftsIntoMolotovDoAfter(Entity<CraftsIntoMolotovComponent> ent, ref CraftMolotovDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        if (!HasComp<PaperComponent>(args.Used))
            return;

        if (!CanCraftMolotovPopup(ent, args.User, true, out var intensity, out _, out _))
            return;

        if (_net.IsClient)
            return;

        var coords = _transform.GetMoverCoordinates(ent);
        var molotov = SpawnAttachedTo(ent.Comp.Spawns, coords);

        var tileFire = EnsureComp<TileFireOnTriggerComponent>(molotov);
        tileFire.Intensity = intensity.Int();
        tileFire.Spawn = intensity >= ent.Comp.BlueFireIntensity
            ? ent.Comp.BlueFire
            : intensity <= ent.Comp.GreenFireIntensity
                ? ent.Comp.GreenFire
                : ent.Comp.DefaultFire;

        Dirty(molotov, tileFire);

        Del(ent);
        Del(args.Used);

        _hands.TryPickupAnyHand(args.User, molotov);
    }

    private void OnTileFireTriggered(Entity<TileFireOnTriggerComponent> ent, ref RMCTriggerEvent args)
    {
        var coords = _transform.GetMoverCoordinates(ent);
        _audio.PlayPvs(ent.Comp.Sound, coords);

        var tile = coords.SnapToGrid(EntityManager);
        var (range, intensity, duration, firePenetrating, fireColor) = GetTileFireStats(ent.Comp);
        SpawnFireDiamond(ent.Comp.Spawn, tile, range, intensity, duration, firePenetrating, fireColor);
        QueueDel(ent);
    }

    /// <summary>
    /// resolves  <see cref="TileFireOnTriggerComponent"/>s effective range/intensity/duration/fire pen -
    /// from its optional <see cref="TileFireOnTriggerComponent.Reagent"/> if set, otherwise its flat field
    /// </summary>
    private (int Range, int? Intensity, int? Duration, bool FirePenetrating, Color? FireColor) GetTileFireStats(TileFireOnTriggerComponent comp)
    {
        if (comp.Reagent is { } reagentId && _rmcReagent.TryIndex(reagentId, out var reagent))
        {
            var flamer = EntityManager.System<SharedRMCFlamerSystem>();
            var stats = flamer.GetFireStats(reagent);
            return (stats.Radius, stats.Intensity, stats.Duration, stats.FirePenetrating, comp.FireColor ?? GetFireColor(reagent));
        }

        return (comp.Range, comp.Intensity, comp.Duration, comp.FirePenetrating, comp.FireColor);
    }

    public Color? GetFireColor(ReagentPrototype reagent)
    {
        if (!reagent.Unknown)
            return null;

        var stats = EntityManager.System<SharedRMCFlamerSystem>().GetFireStats(reagent);
        return GetBurnColor(reagent, stats);
    }

    public Color GetBurnColor(ReagentPrototype reagent, RMCFireStats stats)
    {
        if (!stats.HasFireProperty)
            return reagent.BurnColor;

        if (reagent.Unknown && stats.Intensity >= _whiteFireIntensity)
            return Color.White;

        return reagent.SubstanceColor;
    }

    private void OnDirectionTileFireTriggered(Entity<DirectionalTileFireOnTriggerComponent> ent,
        ref RMCTriggerEvent args)
    {
        var rotation = _transform.GetWorldRotation(ent);
        var coordinates = _transform.GetMoverCoordinates(ent);

        if (ent.Comp.OffsetForward)
            coordinates = coordinates.Offset(rotation.ToWorldVec() / 2);

        ent.Comp.Direction = Angle.FromDegrees(ent.Comp.Direction.ToAngle().Degrees + rotation.Degrees).GetDir();
        Dirty(ent);

        if (ent.Comp.Rebounded)
            coordinates = coordinates.Offset(ent.Comp.Direction);

        _audio.PlayPvs(ent.Comp.Sound, coordinates);

        var intensity = ent.Comp.Intensity;
        var duration = ent.Comp.Duration;
        var firePenetrating = false;
        Color? fireColor = null;
        if (ent.Comp.Reagent is { } reagentId && _rmcReagent.TryIndex(reagentId, out var reagent))
        {
            var flamer = EntityManager.System<SharedRMCFlamerSystem>();
            var stats = flamer.GetFireStats(reagent);
            ent.Comp.Range = stats.Radius;
            intensity = stats.Intensity;
            duration = stats.Duration;
            firePenetrating = stats.FirePenetrating;
            fireColor = GetFireColor(reagent);
        }

        SpawnFireCone(ent, coordinates, intensity, duration, firePenetrating, fireColor);
        QueueDel(ent);
    }

    private void OnTileFireOnTriggerExplosive(Entity<TileFireOnTriggerComponent> ent, ref CMExplosiveTriggeredEvent args)
    {
        var coords = _transform.GetMoverCoordinates(ent).SnapToGrid(EntityManager);
        var (range, intensity, duration, firePenetrating, fireColor) = GetTileFireStats(ent.Comp);
        SpawnFireDiamond(ent.Comp.Spawn, coords, range, intensity, duration, firePenetrating, fireColor);
    }

    private void OnIgniteCollide(Entity<RMCIgniteOnCollideComponent> ent, ref StartCollideEvent args)
    {
        TryIgnite(ent, args.OtherEntity, false);
    }

    private void OnIgniteDamageCollide(Entity<RMCIgniteOnCollideComponent> ent, ref DamageCollideEvent args)
    {
        if (!CanBeIgnited(args.Target, ent, ent.Comp.Intensity, true)) // Direct hits can ignore pyro/firesuit ignition resistance
            return;

        Ignite(args.Target, ent.Comp.Intensity, ent.Comp.Duration, ent.Comp.MaxStacks, tileDamage: ent.Comp.TileDamage);
    }

    private void OnSteppingOnFireRemoved(Entity<SteppingOnFireComponent> ent, ref ComponentRemove args)
    {
        UpdateSteppingArmor(ent);
    }

    private void OnSteppingOnFireGetArmor(Entity<SteppingOnFireComponent> ent, ref CMGetArmorEvent args)
    {
        args.ArmorModifier *= ent.Comp.ArmorMultiplier;
    }

    private void OnCanBeFirePattedInteractHand(Entity<CanBeFirePattedComponent> ent, ref InteractHandEvent args)
    {
        var user = args.User;
        if (args.Target != ent.Owner ||
            user == args.Target ||
            !TryComp(user, out FirePatterComponent? patter) ||
            _entityWhitelist.IsBlacklistPass(patter.Blacklist, ent) ||
            !TryComp(ent, out FlammableComponent? flammable) ||
            !flammable.OnFire)
        {
            return;
        }

        args.Handled = true;
        var time = _timing.CurTime;
        if (time < patter.LastPat + patter.Cooldown)
            return;

        patter.LastPat = time;
        Dirty(user, patter);

        Pat(ent.Owner, patter.Stacks);

        _audio.PlayPredicted(patter.Sound, user, user);
        _popup.PopupClient($"You try to put out the fire on {Name(ent)}!", ent, user, PopupType.SmallCaution);
        _popup.PopupEntity($"{Name(user)} tries to put out the fire on you!", ent, ent, PopupType.SmallCaution);

        var others = Filter.PvsExcept(ent).RemoveWhereAttachedEntity(e => e == user || e == ent.Owner);
        _popup.PopupEntity($"{Name(user)} tries to put out the fire on {Name(ent)}!", ent, others, true);

    }

    private void OnFlammableIgnite(Entity<FlammableComponent> ent, ref IgnitedEvent args)
    {
        EnsureComp<OnFireComponent>(ent);
    }

    private void OnFlammableExtinguished(Entity<FlammableComponent> ent, ref RMCExtinguishedEvent args)
    {
        RemCompDeferred<OnFireComponent>(ent);
        RemCompDeferred<RMCFireBypassActiveComponent>(ent);
    }

    public bool IsOnFire(Entity<FlammableComponent?> ent)
    {
        return Resolve(ent, ref ent.Comp, false) && ent.Comp.OnFire;
    }

    public virtual bool Ignite(Entity<FlammableComponent?> flammable, int intensity, int duration, int? maxStacks, bool igniteDamage = true, DamageSpecifier? tileDamage = null)
    {
        // TODO RMC14
        return false;
    }

    public virtual void Extinguish(Entity<FlammableComponent?> flammable)
    {
    }

    public virtual void Pat(Entity<FlammableComponent?> flammable, int stacks)
    {
    }

    public virtual void AdjustStacks(Entity<FlammableComponent?> flammable, float stacks)
    {
    }

    public virtual void DoStopDropRollAnimation(EntityUid uid)
    {
    }

    private void SpawnFireChain(EntProtoId spawn, EntityUid chain, EntityCoordinates coordinates, int? intensity, int? duration, bool firePenetrating = false, Color? fireColor = null)
    {
        var spawned = SpawnAttachedTo(spawn, coordinates);
        if (intensity != null || duration != null)
        {
            var ignite = EnsureComp<RMCIgniteOnCollideComponent>(spawned);
            var tileFire = EnsureComp<TileFireComponent>(spawned);
            if (intensity != null)
                ignite.Intensity = intensity.Value;

            if (duration != null)
            {
                ignite.Duration = duration.Value;
                tileFire.Duration = TimeSpan.FromSeconds(duration.Value);
            }

            Dirty(spawned, ignite);
        }

        if (fireColor is { } color)
        {
            var fireColorComp = EnsureComp<RMCFireColorComponent>(spawned);
            fireColorComp.Color = color;
            Dirty(spawned, fireColorComp);

            var igniteColor = EnsureComp<RMCIgniteOnCollideComponent>(spawned);
            igniteColor.BurnColor = color;
            Dirty(spawned, igniteColor);
        }

        var onCollide = EnsureComp<DamageOnCollideComponent>(spawned);
        _onCollide.SetChain((spawned, onCollide), chain);

        if (firePenetrating)
        {
            onCollide.IgnoreResistances = true;
            Dirty(spawned, onCollide);
            EnsureComp<RMCFireImmunityBypassComponent>(spawned);
        }
    }

    private void SpawnFires(EntProtoId spawn, EntityCoordinates coordinates, int range, EntityUid chain, int? intensity, int? duration, HashSet<EntityCoordinates>? spawned = null, bool firePenetrating = false, Color? fireColor = null)
    {
        if (_net.IsClient)
            return;

        spawned ??= new HashSet<EntityCoordinates> { coordinates };
        foreach (var cardinal in _rmcMap.CardinalDirections)
        {
            var target = coordinates.Offset(cardinal);
            if (!spawned.Add(target))
                continue;

            var nextRange = SpawnFire(target, spawn, chain, range, intensity, duration, out var cont, firePenetrating, fireColor);
            if (nextRange == 0 || cont)
                continue;

            Timer.Spawn(TimeSpan.FromMilliseconds(50),
                () =>
                {
                    try
                    {
                        SpawnFires(spawn, target, nextRange, chain, intensity, duration, spawned, firePenetrating, fireColor);
                    }
                    catch (Exception e)
                    {
                        Log.Error($"Error occurred spawning fires:\n{e}");
                    }
                });
        }
    }

    //  in cm this spreads out each tick instead of direct spawn idk if this actaully impacts anything tho
    public void SpawnFireDiamond(EntProtoId spawn, EntityCoordinates center, int range, int? intensity = null, int? duration = null, bool firePenetrating = false, Color? fireColor = null)
    {
        var chain = _onCollide.SpawnChain();
        // Ensure the center tile is ignited as part of the diamond.
        SpawnFire(center, spawn, chain, range, intensity, duration, out _, firePenetrating, fireColor);
        SpawnFires(spawn, center, range, chain, intensity, duration, firePenetrating: firePenetrating, fireColor: fireColor);
        _onCollide.CleanupChain(chain);
    }

    public void SpawnFireLines(EntProtoId spawn, EntityCoordinates center, int cardinalRange, int ordinalRange, int? intensity = null, int? duration = null, bool firePenetrating = false, Color? fireColor = null)
    {
        var chain = _onCollide.SpawnChain();
        var spawned = new HashSet<EntityCoordinates>();
        foreach (var direction in DirectionExtensions.AllDirections)
        {
            var range = _rmcMap.CardinalDirections.Contains(direction) ? cardinalRange : ordinalRange;
            var nextRange = range;
            var target = center.Offset(direction);
            while (nextRange > 0)
            {
                if (!spawned.Add(target))
                    continue;

                nextRange = SpawnFire(target, spawn, chain, nextRange, intensity, duration, out var cont, firePenetrating, fireColor);
                target = target.Offset(direction);
                if (cont)
                    break;
            }
        }

        _onCollide.CleanupChain(chain);
    }

    public int SpawnFire(EntityCoordinates target, EntProtoId spawn, EntityUid chain, int range, int? intensity, int? duration, out bool cont, bool firePenetrating = false, Color? fireColor = null)
    {
        cont = false;
        if (!_rmcMap.TryGetTileDef(target, out var tile) ||
            tile.ID == ContentTileDefinition.SpaceID)
        {
            cont = true;
            return range;
        }

        if (_rmcMap.HasAnchoredEntityEnumerator<TileFireComponent>(target, out var oldTileFire))
        {
            if (spawn == oldTileFire.Comp.Id)
            {
                cont = true;
                return range;
            }

            QueueDel(oldTileFire);
        }

        var nextRange = range - 1;
        var anchored = _rmcMap.GetAnchoredEntitiesEnumerator(target);
        while (anchored.MoveNext(out var uid))
        {
            if (_blockTileFireQuery.HasComp(uid))
            {
                nextRange = 0;
                break;
            }

            if (_tag.HasAnyTag(uid, StructureTag, WallTag) &&
                !_doorQuery.HasComp(uid))
            {
                nextRange = 0;
                break;
            }
        }

        SpawnFireChain(spawn, chain, target, intensity, duration, firePenetrating, fireColor);
        return nextRange;
    }

    /// <summary>
    ///     Spawns fire in a cone shape in the direction the entity is facing.
    /// </summary>
    private void SpawnFireCone(Entity<DirectionalTileFireOnTriggerComponent> ent, EntityCoordinates center, int? intensity = null, int? duration = null, bool firePenetrating = false, Color? fireColor = null)
    {
        var chain = _onCollide.SpawnChain();

        if (_net.IsClient)
            return;

        ent.Comp.DiagonalRange = (int)Math.Floor((double)ent.Comp.Range / 2);
        Dirty(ent);

        var initialShot = !ent.Comp.InitialSpread;
        var target = center;
        var targets = new HashSet<EntityCoordinates> { };

        while (ent.Comp.Range > 0)
        {
            var shapeTargets = AddTarget(ent, target, initialShot);
            foreach (var coordinate in shapeTargets)
            {
                targets.Add(coordinate);
            }

            initialShot = false;
            var anchored = _rmcMap.GetAnchoredEntitiesEnumerator(target);
            while (anchored.MoveNext(out var uid))
            {
                if (_tag.HasAnyTag(uid, WallTag) &&
                    !_doorQuery.HasComp(uid))
                {
                    ent.Comp.Range = 0;
                    break;
                }
            }

            target = ChangeTarget(target, ent.Comp.Direction);
            ent.Comp.Range--;
            ent.Comp.DiagonalRange--;
        }

        foreach (var ignitionTarget in targets)
        {
            if (CheckViableTile(ent, ignitionTarget))
                SpawnFireChain(ent.Comp.Spawn, chain, ignitionTarget, intensity, duration, firePenetrating, fireColor);
        }

        _onCollide.CleanupChain(chain);
    }

    private EntityCoordinates ChangeTarget(EntityCoordinates target, Direction direction)
    {
        return target.Offset(direction);
    }

    /// <summary>
    ///     Returns targets based on the direction the entity that spawns the fires is facing.
    /// </summary>
    /// <param name="ent">The entity creating the fire</param>
    /// <param name="target">The tile the fire is being spawned from</param>
    /// <param name="initialShot">If </param>
    /// <returns>Returns a list of potential targets for a fire to be spawned on</returns>
    private HashSet<EntityCoordinates> AddTarget(Entity<DirectionalTileFireOnTriggerComponent> ent, EntityCoordinates target, bool initialShot)
    {
        var targets = new HashSet<EntityCoordinates> { target };

        var width = ent.Comp.Width;
        var widthExtension = ent.Comp.Width + 1;
        var degrees = ent.Comp.Direction.ToAngle().Degrees;

        var centerTarget = target;
        var leftTarget = target;
        var rightTarget = target;

        while (width > 0)
        {
            //Logic to get the targets if the entity is facing an ordinal direction
            if ((int)degrees % 90 != 0)
            {
                while (widthExtension > 0 && ent.Comp.DiagonalRange > 0)
                {
                    centerTarget = ChangeTarget(centerTarget, ent.Comp.Direction);
                    leftTarget = ChangeTarget(leftTarget, Angle.FromDegrees(degrees - degrees % 90).GetDir());
                    rightTarget = ChangeTarget(rightTarget, Angle.FromDegrees(degrees + degrees % 90).GetDir());

                    targets.Add(leftTarget);
                    targets.Add(rightTarget);
                    targets.Add(centerTarget);

                    widthExtension--;
                }
            }
            //Logic to get the targets when an entity is facing a cardinal direction
            else if (!initialShot)
            {
                leftTarget = ChangeTarget(leftTarget, Angle.FromDegrees(degrees - 90).GetDir());
                rightTarget = ChangeTarget(rightTarget, Angle.FromDegrees(degrees + 90).GetDir());
                targets.Add(leftTarget);
                targets.Add(rightTarget);
            }

            width--;
        }

        return targets;
    }

    /// <summary>
    ///     Checks if the targeted tile is viable for a fire to be spawned on and removes any existing fires from the tile.
    /// </summary>
    private bool CheckViableTile(Entity<DirectionalTileFireOnTriggerComponent> ent, EntityCoordinates target)
    {
        if (!_rmcMap.TryGetTileDef(target, out var tile) ||
            tile.ID == ContentTileDefinition.SpaceID)
        {
            return false;
        }

        if (_rmcMap.HasAnchoredEntityEnumerator<TileFireComponent>(target, out var oldTileFire))
        {
            QueueDel(oldTileFire);
        }

        return true;
    }

    private bool CanCraftMolotovPopup(Entity<CraftsIntoMolotovComponent> ent, EntityUid user, bool popup, out FixedPoint2 intensity, out FixedPoint2 duration, out bool firePenetrating)
    {
        intensity = default;
        duration = default;
        firePenetrating = false;
        if (!_solutionContainer.TryGetSolution(ent.Owner, ent.Comp.SolutionId, out _, out var solution) ||
            solution.Volume <= FixedPoint2.Zero)
        {
            if (popup)
                _popup.PopupClient($"The {Name(ent)} is empty...", ent, user, PopupType.SmallCaution);

            return false;
        }

        var flamer = EntityManager.System<SharedRMCFlamerSystem>();
        var aggregate = flamer.GetAggregateFireStats(solution);
        intensity = aggregate.Intensity;
        duration = aggregate.Duration;
        firePenetrating = aggregate.FirePenetrating;

        if (intensity < ent.Comp.MinIntensity)
        {
            if (popup)
            {
                var msg = $"There's not enough flammable liquid in the {Name(ent)}!";
                _popup.PopupClient(msg, ent, user, PopupType.SmallCaution);
            }

            return false;
        }

        intensity = FixedPoint2.Min(intensity, ent.Comp.MaxIntensity);
        return true;
    }

    private void OnPlasmaFrenzyIgnite(Entity<PlasmaFrenzyComponent> ent, ref IgnitedEvent args)
    {
        if (!TryComp<XenoPlasmaComponent>(ent, out var plasma))
            return;

        if (plasma.Plasma < plasma.MaxPlasma && _net.IsServer)
        {
            _emote.TryEmoteWithChat(ent, ent.Comp.RoarEmote);
            _popup.PopupEntity(Loc.GetString("rmc-xeno-plasma-frenzy-fire"), ent, ent, PopupType.SmallCaution);
        }
        _plasma.SetPlasma((ent, plasma), plasma.MaxPlasma);
    }

    private void OnGetIgnitionEquipmentImmunity(Entity<RMCImmuneToIgnitionComponent> ent, ref InventoryRelayedEvent<GetIgnitionImmunityEvent> args)
    {
        OnGetIgnitionImmunity(ent, ref args.Args);
    }

    private void OnGetIgnitionImmunity(Entity<RMCImmuneToIgnitionComponent> ent, ref GetIgnitionImmunityEvent args)
    {
        if (ent.Comp.IntensityResistance < args.Intensity)
            return;

        if (!ent.Comp.ImmuneToDirectHits && args.DirectHit)
            return;

        if (args.Fire is { } fire && _entityWhitelist.IsWhitelistPass(ent.Comp.BypassWhitelist, fire))
            return;

        args.Ignite = false;
    }

    private void OnIgnitionImmunityExamined(Entity<RMCImmuneToIgnitionComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(RMCImmuneToIgnitionComponent)))
        {
            args.PushMarkup(Loc.GetString("rmc-immune-to-ignition-examine", ("ent", ent), ("direct", ent.Comp.ImmuneToDirectHits)));
        }
    }

    private void OnImmuneToTileFireGet(Entity<RMCImmuneToFireTileDamageComponent> ent, ref RMCGetFireImmunityEvent args)
    {
        if (args.Fire == null)
        {
            args.Immune = true;
            return;
        }

        if (_entityWhitelist.IsWhitelistPass(ent.Comp.BypassWhitelist, args.Fire.Value))
            return;

        args.Immune = true;
    }

    private void OnImmuneToTileFireExamined(Entity<RMCImmuneToFireTileDamageComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(RMCImmuneToFireTileDamageComponent)))
        {
            args.PushMarkup(Loc.GetString("rmc-immune-to-fire-tile-damage-examine", ("ent", ent)));
        }
    }

    private void OnFireArmorDebuffModifierExamined(Entity<RMCFireArmorDebuffModifierComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(RMCFireArmorDebuffModifierComponent)))
        {
            args.PushMarkup(Loc.GetString("rmc-fire-armor-debuff-modifier-examine", ("ent", ent), ("percentage",
                $"{(ent.Comp.DebuffModifier - 1) * 100:F0}")));
        }
    }

    public void SetIntensityDuration(Entity<RMCIgniteOnCollideComponent?, DamageOnCollideComponent?, TileFireComponent?> ent, int? intensity, int? duration, bool firePenetrating = false, Color? fireColor = null)
    {
        Resolve(ent, ref ent.Comp1, ref ent.Comp2, ref ent.Comp3, false);
        if (ent.Comp1 != null)
        {
            if (intensity != null)
                ent.Comp1.Intensity = intensity.Value;

            if (duration != null)
                ent.Comp1.Duration = duration.Value;

            // mob ignited by this fire picks up the same reagent color
            if (fireColor is { } igniteColor)
                ent.Comp1.BurnColor = igniteColor;

            Dirty(ent, ent.Comp1);
        }

        if (fireColor is { } color)
        {
            var fireColorComp = EnsureComp<RMCFireColorComponent>(ent.Owner);
            fireColorComp.Color = color;
            Dirty(ent.Owner, fireColorComp);
        }

        if (ent.Comp2 != null)
        {
            if (intensity != null)
                ent.Comp2.Damage.DamageDict[HeatDamage] = intensity.Value * ent.Comp2.DirectHitMultiplier;

            if (firePenetrating)
                ent.Comp2.IgnoreResistances = true;

            Dirty(ent, ent.Comp2);
        }

        if (ent.Comp3 != null)
        {
            if (duration != null)
                ent.Comp3.Duration = TimeSpan.FromSeconds(duration.Value);

            Dirty(ent, ent.Comp3);
        }

        if (firePenetrating)
            EnsureComp<RMCFireImmunityBypassComponent>(ent.Owner);
    }

    private bool ShouldIgnoreTileFire(EntityUid uid)
    {
        return _blockTileFireQuery.HasComp(uid) || _vehicleRiderQuery.HasComp(uid);
    }

    private void TryIgnite(Entity<RMCIgniteOnCollideComponent> ent, EntityUid other, bool checkIgnited, bool? bothAnchored = null)
    {
        // This will ignite too much during hijack otherwise, including fires
        if (!_damageableQuery.HasComp(other))
            return;

        var isTileFire = _tileFireQuery.HasComp(ent);
        if (isTileFire && ShouldIgnoreTileFire(other))
        {
            RemCompDeferred<SteppingOnFireComponent>(other);
            return;
        }

        var flammableEnt = new Entity<FlammableComponent?>(other, _flammableQuery.CompOrNull(other));

        // Skip anchored entities without FlammableComponent unless this fire can reduce their armor
        if (flammableEnt.Comp == null && isTileFire)
        {
            bothAnchored ??= Transform(other).Anchored && Transform(ent).Anchored;

            if (bothAnchored is true && !CanApplyFireArmorDebuff(ent.Comp, other))
                return;
        }

        EnsureComp<SteppingOnFireComponent>(other);
        if (flammableEnt.Comp == null)
            return;

        var wasOnFire = IsOnFire(flammableEnt);
        if (checkIgnited && wasOnFire)
            return;

        if (!CanBeIgnited(other, ent, ent.Comp.Intensity))
            return;

        // Check RMCImmuneToFireTileDamageComponent for ignition immunity
        var tileEv = new RMCGetFireImmunityEvent(ent);
        RaiseLocalEvent(other, ref tileEv);

        if (!tileEv.Ignite)
            return;

        if (!Ignite(flammableEnt, ent.Comp.Intensity, ent.Comp.Duration, ent.Comp.MaxStacks, tileDamage:ent.Comp.TileDamage))
            return;

        ChangeBurnColor(flammableEnt, ent.Comp.BurnColor);

        // If this fire can bypass immunity, mark the target as having bypass-active fire
        if (!CanFireBypassImmunity(ent, other))
        {
            // If the fire can't bypass immunity, ensure the bypass component is removed
            RemCompDeferred<RMCFireBypassActiveComponent>(other);
        }
        else
        {
            // If the fire can bypass immunity, add the bypass component
            EnsureComp<RMCFireBypassActiveComponent>(other);
        }

        if (!wasOnFire && IsOnFire(flammableEnt) && CanFireBypassImmunity(ent, other))
            _damageable.TryChangeDamage(flammableEnt, flammableEnt.Comp.Damage * ent.Comp.Intensity, true);
    }

    private bool CanApplyFireArmorDebuff(RMCIgniteOnCollideComponent fire, EntityUid target)
    {
        if (fire.ArmorMultiplier < 1 && fire.TileDamage is not null)
            return _entityWhitelist.IsWhitelistPassOrNull(fire.ArmorWhitelist, target);

        return false;
    }

    private void UpdateSteppingArmor(Entity<SteppingOnFireComponent> ent, RMCIgniteOnCollideComponent? fire = null)
    {
        var multiplier = 1.0;
        if (fire != null && CanApplyFireArmorDebuff(fire, ent))
        {
            multiplier = fire.ArmorMultiplier;
            if (TryComp<RMCFireArmorDebuffModifierComponent>(ent, out var mod))
                multiplier *= mod.DebuffModifier;
        }

        if (ent.Comp.ArmorMultiplier.Equals(multiplier))
            return;

        ent.Comp.ArmorMultiplier = multiplier;
        Dirty(ent);

        _armor.UpdateArmorValue((ent, null));
    }

    private void ApplyTileEffect(Entity<SteppingOnFireComponent> ent, RMCIgniteOnCollideComponent ignite, EntityUid fireEntity)
    {
        UpdateSteppingArmor(ent, ignite);
        if (ignite.TileDamage is not { } tile)
            return;

        var timing = _timing.CurTime;
        var stepping = ent.Comp;
        var uid = ent.Owner;

        var coords = _transform.GetMoverCoordinates(uid);
        if (stepping.LastPosition is { } last &&
            last.TryDistance(EntityManager, _transform, coords, out var distance))
        {
            stepping.Distance += distance;
            if (stepping.Distance >= 1)
            {
                stepping.Distance = 0;
                if (CanFireBypassImmunity(fireEntity, uid))
                    _damageable.TryChangeDamage(uid, tile * ignite.Intensity, true);
            }
        }

        if (!_flammableQuery.TryComp(ent.Owner, out var flammable))
            return;

        // Check for ignition immunity before igniting
        var canIgnite = CanBeIgnited(uid, fireEntity, ignite.Intensity);

        if (canIgnite)
        {
            Ignite((uid, flammable), ignite.Intensity, ignite.Duration, ignite.MaxStacks, tileDamage:ignite.TileDamage);
            ChangeBurnColor(uid, ignite.BurnColor);

            // If this fire can bypass immunity, mark the target as having bypass-active fire
            if (!CanFireBypassImmunity(fireEntity, uid))
            {
                // If the fire can't bypass immunity, ensure the bypass component is removed
                RemCompDeferred<RMCFireBypassActiveComponent>(uid);
            }
            else
            {
                // If the fire can bypass immunity, add the bypass component
                EnsureComp<RMCFireBypassActiveComponent>(uid);
            }
        }
        else if (CanFireBypassImmunity(fireEntity, uid))
        {
            // Damaging entities that are immune to being ignited but NOT immune to the fire's damage
            // Same update rate as FlammableSystem
            var ev = new GetFireProtectionEvent();
            RaiseLocalEvent(uid, ref ev);

            if (_inventoryQuery.TryComp(uid, out var inv))
                _inventory.RelayEvent((uid, inv), ref ev);

            if (ent.Comp.UpdateAt <= timing)
            {
                _damageable.TryChangeDamage(uid, ignite.Intensity / 5f * flammable.Damage * ev.Multiplier, true, false);
                ent.Comp.UpdateAt = timing + ent.Comp.UpdateTime;
            }
        }

        stepping.LastPosition = coords;
    }

    private bool TryGetSteppingFire(Entity<PhysicsComponent?> ent, out Entity<RMCIgniteOnCollideComponent> fire)
    {
        _steppingContacts.Clear();
        _physics.GetContactingEntities(ent, _steppingContacts, approximate: true);
        foreach (var contact in _steppingContacts)
        {
            if (!_igniteOnCollideQuery.TryComp(contact, out var ignite))
                continue;

            fire = (contact, ignite);
            return true;
        }

        // Static bodies do not produce contacts with static tile fires
        _nearbyFires.Clear();
        _entityLookup.GetEntitiesInRange(Transform(ent).Coordinates, StandingFireLookupRadius, _nearbyFires, LookupFlags.Static | LookupFlags.Sensors);
        foreach (var nearby in _nearbyFires)
        {
            fire = nearby;
            return true;
        }

        fire = default;
        return false;
    }

    /// <summary>
    /// Checks if a fire entity can deal damage to an entity that has fire immunity.
    /// </summary>
    /// <param name="fireEntity">The fire entity (like a tile fire) that might deal damage</param>
    /// <param name="targetEntity">The entity that might have fire immunity</param>
    /// <returns>True if damage should be dealt, false if it should be blocked by immunity</returns>
    public bool CanFireBypassImmunity(EntityUid fireEntity, EntityUid targetEntity)
    {
        var tileEv = new RMCGetFireImmunityEvent(fireEntity);
        RaiseLocalEvent(targetEntity, ref tileEv);

        // If the fire has a bypass component, it can always bypass immunity
        if (!tileEv.IgnorePenetration && HasComp<RMCFireImmunityBypassComponent>(fireEntity))
            return true;

        return !tileEv.Immune;
    }

    /// <summary>
    /// Checks if an entity can be ignited by a specific fire source, considering immunity components.
    /// </summary>
    /// <param name="target">The entity that might be ignited</param>
    /// <param name="fireSource">The fire source attempting to ignite the target</param>
    /// <param name="intensity">How powerful the fire is</param>
    /// <returns>True if the target can be ignited, false if immunity blocks it</returns>
    public bool CanBeIgnited(EntityUid target, EntityUid fireSource, int intensity, bool directHit = false)
    {
        var ev = new GetIgnitionImmunityEvent(intensity, directHit, fireSource);
        RaiseLocalEvent(target, ref ev);
        RaiseLocalEvent(ref ev);

        if (_inventoryQuery.TryComp(target, out var inv))
            _inventory.RelayEvent((target, inv), ref ev);

        return ev.Ignite;
    }

    public void ChangeBurnColor(EntityUid target, Color color)
    {
        var fireColorComp = EnsureComp<RMCFireColorComponent>(target);
        fireColorComp.Color = color;
        Dirty(target, fireColorComp);
    }

    public void IgniteOnProjectileHit(EntityUid projectile, Reagent reagent)
    {
        AddComp(projectile, new IgniteOnProjectileHitComponent
        {
            BurnColor = reagent.SubstanceColor,
            Duration = reagent.Duration,
            Intensity = reagent.Intensity,
        }, true);
    }

    private void RunIgniteOnCollide()
    {
        try
        {
            var applyQuery = EntityQueryEnumerator<RMCIgniteOnCollideComponent, TransformComponent>();
            while (applyQuery.MoveNext(out var uid, out var apply, out var xform))
            {
                var coords = xform.ParentUid == xform.GridUid ? xform.Coordinates : uid.ToCoordinates();
                var enumerator = _rmcMap.GetAnchoredEntitiesEnumerator(xform.GridUid, coords);
                while (enumerator.MoveNext(out var contact))
                {
                    TryIgnite((uid, apply), contact, true, xform.Anchored);
                }

                if (apply.InitDamaged)
                    continue;

                apply.InitDamaged = true;
                Dirty(uid, apply);

                foreach (var contact in _physics.GetEntitiesIntersectingBody(uid, (int)apply.Collision))
                {
                    TryIgnite((uid, apply), contact, true);
                }

                _onCollide.DisableDamageOnCollide(uid);
            }
        }
        catch (Exception e)
        {
            Log.Error($"Error processing {nameof(RMCIgniteOnCollideComponent)}:\n{e}");
        }
    }

    private void RunTileFires()
    {
        try
        {
            var time = _timing.CurTime;
            var tileFireQuery = EntityQueryEnumerator<TileFireComponent>();
            while (tileFireQuery.MoveNext(out var uid, out var fire))
            {
                var despawnAt = fire.SpawnedAt + fire.Duration;
                var timeLeft = despawnAt - time;
                if (timeLeft <= TimeSpan.Zero)
                {
                    QueueDel(uid);
                    continue;
                }

                TileFireVisuals stage;
                if (time < fire.SpawnedAt + fire.BigFireDuration)
                    stage = TileFireVisuals.Four;
                else if (timeLeft < fire.Duration * 0.33)
                    stage = TileFireVisuals.One;
                else if (timeLeft < fire.Duration * 0.66)
                    stage = TileFireVisuals.Two;
                else
                    stage = TileFireVisuals.Three;

                if (fire.LastVisualStage == stage)
                    continue;

                _appearance.SetData(uid, TileFireLayers.Base, stage);
                fire.LastVisualStage = stage;
            }
        }
        catch (Exception e)
        {
            Log.Error($"Error processing {nameof(TileFireComponent)}:\n{e}");
        }
    }

    private void RunExtinguishFire()
    {
        try
        {
            var extinguishQuery = EntityQueryEnumerator<ExtinguishFireComponent>();
            while (extinguishQuery.MoveNext(out var uid, out var extinguish))
            {
                if (extinguish.Extinguished)
                    continue;

                extinguish.Extinguished = true;
                Dirty(uid, extinguish);

                var intersecting = _physics.GetEntitiesIntersectingBody(uid, (int)extinguish.Collision);
                foreach (var entIntersecting in intersecting)
                {
                    if (!_flammableQuery.TryComp(entIntersecting, out var flammable))
                        continue;

                    var ev = new ExtinguishFireAttemptEvent(uid, entIntersecting);
                    RaiseLocalEvent(uid, ref ev);

                    if (!ev.Cancelled)
                        Extinguish((entIntersecting, flammable));
                }
            }
        }
        catch (Exception e)
        {
            Log.Error($"Error processing {nameof(ExtinguishFireComponent)}:\n{e}");
        }
    }

    private void RunSprayExtinguishTileFire()
    {
        try
        {
            var tileExtinguishQuery = EntityQueryEnumerator<SprayExtinguishTileFireComponent>();
            while (tileExtinguishQuery.MoveNext(out var uid, out var extinguishTile))
            {
                if (extinguishTile.Extinguished)
                    continue;

                extinguishTile.Extinguished = true;
                Dirty(uid, extinguishTile);

                var anchored = _rmcMap.GetAnchoredEntitiesEnumerator(uid);

                while (anchored.MoveNext(out var anchorUid))
                {
                    if (!_tileFireQuery.TryComp(anchorUid, out var tileFire))
                        continue;

                    tileFire.Duration -= extinguishTile.ExtinguishAmount * tileFire.SprayExtinguishMultiplier;
                    Dirty(anchorUid, tileFire);
                }
            }
        }
        catch (Exception e)
        {
            Log.Error($"Error processing {nameof(SprayExtinguishTileFireComponent)}:\n{e}");
        }
    }

    private void RunSteppingOnFire()
    {
        try
        {
            var steppingQuery = EntityQueryEnumerator<SteppingOnFireComponent, PhysicsComponent>();
            while (steppingQuery.MoveNext(out var uid, out var stepping, out var body))
            {
                if (ShouldIgnoreTileFire(uid) || !TryGetSteppingFire((uid, body), out var fire))
                {
                    UpdateSteppingArmor((uid, stepping));
                    RemCompDeferred(uid, stepping);
                    continue;
                }

                var previousState = (stepping.LastPosition, stepping.Distance, stepping.UpdateAt);
                ApplyTileEffect((uid, stepping), fire.Comp, fire.Owner);

                if (previousState != (stepping.LastPosition, stepping.Distance, stepping.UpdateAt))
                    Dirty(uid, stepping);
            }
        }
        catch (Exception e)
        {
            Log.Error($"Error processing {nameof(SteppingOnFireComponent)}:\n{e}");
        }
    }

    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        RunIgniteOnCollide();
        RunTileFires();
        RunExtinguishFire();
        RunSprayExtinguishTileFire();
        RunSteppingOnFire();
    }
}

[ByRefEvent]
public sealed class GetIgnitionImmunityEvent : EntityEventArgs, IInventoryRelayEvent
{
    public SlotFlags TargetSlots { get; } = ~SlotFlags.POCKET;

    public bool Ignite;
    public bool DirectHit;
    public int Intensity;
    public EntityUid? Fire;

    public GetIgnitionImmunityEvent(int intensity, bool directHit, EntityUid? fire = null)
    {
        Ignite = true;
        DirectHit = directHit;
        Intensity = intensity;
        Fire = fire;
    }
}

[ByRefEvent]
public record struct RMCGetFireImmunityEvent(EntityUid? Fire, bool Ignite = true, bool Immune = false, bool IgnorePenetration = false);
