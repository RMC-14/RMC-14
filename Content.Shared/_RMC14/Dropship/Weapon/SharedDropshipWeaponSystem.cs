using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Camera;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Dropship.AttachmentPoint;
using Content.Shared._RMC14.Dropship.ElectronicSystem;
using Content.Shared._RMC14.Dropship.FireMission;
using Content.Shared._RMC14.Dropship.Utility.Components;
using Content.Shared._RMC14.Dropship.Utility.Systems;
using Content.Shared._RMC14.PayloadDeployment.Components;
using Content.Shared._RMC14.PayloadDeployment.Systems;
using Content.Shared._RMC14.Explosion;
using Content.Shared._RMC14.Explosion.Implosion;
using Content.Shared._RMC14.Item.Deploy;
using Content.Shared._RMC14.Map;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared._RMC14.Medical.MedevacStretcher;
using Content.Shared._RMC14.OnCollide;
using Content.Shared._RMC14.ParaDrop;
using Content.Shared._RMC14.PowerLoader;
using Content.Shared._RMC14.Rangefinder;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Sentry.Flag;
using Content.Shared._RMC14.Weapons.Ranged;
using Content.Shared.Administration.Logs;
using Content.Shared.Chat;
using Content.Shared.Coordinates;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Examine;
using Content.Shared.Explosion.EntitySystems;
using Content.Shared.GameTicking;
using Content.Shared.IgnitionSource;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Light.Components;
using Content.Shared.NameModifier.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.Tag;
using Content.Shared.Throwing;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using static Content.Shared._RMC14.Dropship.Weapon.DropshipTerminalWeaponsComponent;
using static Content.Shared._RMC14.Dropship.Weapon.DropshipTerminalWeaponsScreen;

namespace Content.Shared._RMC14.Dropship.Weapon;

public abstract partial class SharedDropshipWeaponSystem : EntitySystem
{
    [Dependency] protected SharedTransformSystem TransformSystem = default!;

    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private AreaSystem _area = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ISharedChatManager _chat = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedDoorSystem _door = default!;
    [Dependency] private SharedDropshipSystem _dropship = default!;
    [Dependency] private SharedRMCEquipmentDeployerSystem _equipmentDeployer = default!;
    [Dependency] private DropshipUtilitySystem _dropshipUtility = default!;
    [Dependency] private EntityLookupSystem _entityLookup = default!;
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private FireMissionSystem _fireMission = default!;
    [Dependency] private NameModifierSystem _name = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedOnCollideSystem _onCollide = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private SharedPointLightSystem _pointLight = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private PowerLoaderSystem _powerloader = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedRMCCameraSystem _rmcCamera = default!;
    [Dependency] private SharedRMCFlammableSystem _rmcFlammable = default!;
    [Dependency] private SharedRMCExplosionSystem _rmcExplosion = default!;
    [Dependency] private RMCImplosionSystem _rmcImplosion = default!;
    [Dependency] private SharedRMCOrbitalDeploySystem _orbitalDeploy = default!;
    [Dependency] private SkillsSystem _skills = default!;
    [Dependency] private SquadSystem _squad = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private TagSystem _tagSystem = default!;

    private EntityQuery<RMCWallExplosionDeletableComponent> _wallDeletableQuery;

    private static readonly EntProtoId DropshipTargetMarker = "RMCLaserDropshipTarget";
    private static readonly TimeSpan MinTravelTime = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan DefaultMarkerDuration = TimeSpan.FromSeconds(1);
    private const string SpotlightState = "spotlights_";

    public bool CasDebug { get; private set; }
    private readonly HashSet<Entity<DamageableComponent>> _damageables = new();
    private readonly HashSet<Entity<DropshipTargetComponent>> _roofTargets = new();
    private readonly List<EntityUid> _targetsToRemove = new();
    private int _nextId = 1;

    public override void Initialize()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);

        SubscribeLocalEvent<FlareSignalComponent, IgnitionEvent>(OnFlareSignalIgnition);
        SubscribeLocalEvent<FlareSignalComponent, GettingPickedUpAttemptEvent>(OnFlareSignalPickupAttempt);
        SubscribeLocalEvent<FlareSignalComponent, ExaminedEvent>(OnFlareSignalExamined);
        SubscribeLocalEvent<FlareSignalComponent, DroppedEvent>(OnFlareSignalDropped);
        SubscribeLocalEvent<FlareSignalComponent, ThrownEvent>(OnFlareSignalThrown);
        SubscribeLocalEvent<FlareSignalComponent, GrenadeContentThrownEvent>(OnFlareSignalGrenadeContentThrown);
        SubscribeLocalEvent<FlareSignalComponent, StopThrowEvent>(OnFlareSignalStopThrow);
        SubscribeLocalEvent<FlareSignalComponent, ContainerGettingInsertedAttemptEvent>(OnFlareSignalContainerGettingInsertedAttempt);

        SubscribeLocalEvent<DropshipTerminalWeaponsComponent, MapInitEvent>(OnTerminalMapInit);
        SubscribeLocalEvent<DropshipTerminalWeaponsComponent, BoundUIOpenedEvent>(OnTerminalBUIOpened);
        SubscribeLocalEvent<DropshipTerminalWeaponsComponent, BoundUIClosedEvent>(OnTerminalBUIClosed);

        SubscribeLocalEvent<DropshipTargetComponent, MapInitEvent>(OnDropshipTargetMapInit);
        SubscribeLocalEvent<DropshipTargetComponent, ComponentRemove>(OnDropshipTargetRemove);
        SubscribeLocalEvent<DropshipTargetComponent, EntityTerminatingEvent>(OnDropshipTargetRemove);
        SubscribeLocalEvent<DropshipTargetComponent, ExaminedEvent>(OnActiveFlareExamined);
        SubscribeLocalEvent<DropshipTargetComponent, EquipmentUnDeployedEvent>(OnDropshipTargetUndeployed);
        SubscribeLocalEvent<RoofingEntityChangedEvent>(OnRoofingChanged);

        SubscribeLocalEvent<ActiveFlareSignalComponent, RefreshNameModifiersEvent>(OnRefreshNameModifier);

        SubscribeLocalEvent<DropshipTargetEyeComponent, ComponentRemove>(OnDropshipTargetEyeRemove);
        SubscribeLocalEvent<DropshipTargetEyeComponent, EntityTerminatingEvent>(OnDropshipTargetEyeRemove);

        SubscribeLocalEvent<DropshipAmmoComponent, ExaminedEvent>(OnAmmoExamined);
        SubscribeLocalEvent<DropshipAmmoComponent, PowerLoaderInteractEvent>(OnAmmoInteract);

        SubscribeLocalEvent<ActivateDropshipWeaponOnSpawnComponent, MapInitEvent>(OnDropshipWeaponOnSpawnFire);
        _wallDeletableQuery = GetEntityQuery<RMCWallExplosionDeletableComponent>();

        Subs.BuiEvents<DropshipTerminalWeaponsComponent>(DropshipTerminalWeaponsUi.Key,
            subs =>
            {
                subs.Event<DropshipTerminalWeaponsChangeScreenMsg>(OnWeaponsChangeScreenMsg);
                subs.Event<DropshipTerminalWeaponsQuickModeMsg>(OnWeaponsQuickModeMsg);
                subs.Event<DropshipTerminalWeaponsChooseWeaponMsg>(OnWeaponsChooseWeaponMsg);
                subs.Event<DropshipTerminalWeaponsChooseMedevacMsg>(OnWeaponsChooseMedevacMsg);
                subs.Event<DropshipTerminalWeaponsChooseFultonMsg>(OnWeaponsChooseFultonMsg);
                subs.Event<DropshipTerminalWeaponsChooseParaDropMsg>(OnWeaponsChooseParaDropMsg);
                subs.Event<DropshipTerminalWeaponsChooseSpotlightMsg>(OnWeaponsChooseSpotlightMsg);
                subs.Event<DropshipTerminalWeaponsChooseEquipmentDeployerMsg>(OnWeaponsChooseEquipmentDeployerMsg);
                subs.Event<DropshipTerminalWeaponsChooseLaunchBayMsg>(OnWeaponsChooseLaunchBayMsg);
                subs.Event<DropshipTerminalWeaponsFireMsg>(OnWeaponsFireMsg);
                subs.Event<DropshipTerminalWeaponsNightVisionMsg>(OnWeaponsNightVisionMsg);
                subs.Event<DropshipTerminalWeaponsExitMsg>(OnWeaponsExitMsg);
                subs.Event<DropshipTerminalWeaponsCancelMsg>(OnWeaponsCancelMsg);
                subs.Event<DropshipTerminalWeaponsAdjustOffsetMsg>(OnWeaponsAdjustOffset);
                subs.Event<DropshipTerminalWeaponsResetOffsetMsg>(OnWeaponsResetOffset);
                subs.Event<DropshipTerminalWeaponsSetPageMsg>(OnSetPage);
                subs.Event<DropshipTerminalWeaponsFilterMsg>(OnFilterTargets);
                subs.Event<DropshipTerminalWeaponsTargetsSelectMsg>(OnWeaponsTargetsSelect);
                subs.Event<DropshipTerminalWeaponsMedevacSelectMsg>(OnWeaponsMedevacSelect);
                subs.Event<DropshipTerminalWeaponsFultonSelectMsg>(OnWeaponsFultonSelect);
                subs.Event<DropShipTerminalWeaponsParaDropTargetSelectMsg>(OnWeaponsParaDropSelect);
                subs.Event<DropShipTerminalWeaponsSpotlightToggleMsg>(OnWeaponsSpotlightSelect);
                subs.Event<DropShipTerminalWeaponsEquipmentDeployToggleMsg>(OnEquipmentDeploy);
                subs.Event<DropShipTerminalWeaponsEquipmentAutoDeployToggleMsg>(OnEquipmentToggleAutoDeploy);
                subs.Event<DropshipTerminalWeaponsCreateFireMissionMsg>(OnCreateFireMission);
                subs.Event<DropshipTerminalWeaponsViewFireMissionMsg>(OnViewFireMission);
                subs.Event<DropshipTerminalWeaponsSetFireMissionLengthMsg>(OnSetFireMissionLength);
                subs.Event<DropshipTerminalWeaponsEditFireMissionMsg>(OnEditFireMission);
                subs.Event<DropshipTerminalWeaponsDeleteFireMissionMsg>(OnDeleteFireMission);
                subs.Event<DropshipTerminalWeaponsSelectFireMissionMsg>(OnSelectFireMission);
                subs.Event<DropshipTerminalWeaponsSelectStrikeVectorMsg>(OnSelectStrikeVector);
                subs.Event<DropShipTerminalWeaponsLaunchOrdnanceMsg>(OnWeaponsLaunchOrdnance);
            });

        Subs.CVar(_config, RMCCVars.RMCDropshipCASDebug, v => CasDebug = v, true);
    }

    private void SetTerminalTargets(Entity<DropshipTerminalWeaponsComponent> terminal, NetEntity? target, EntityUid? cameraTarget)
    {
        var selectionChanged = target != terminal.Comp.Target;
        if (selectionChanged)
        {
            terminal.Comp.Target = target;
            DirtyField(terminal.Owner, terminal.Comp, nameof(DropshipTerminalWeaponsComponent.Target));
        }

        if (cameraTarget != terminal.Comp.CameraTarget)
        {
            RemovePvsActors(terminal);
            terminal.Comp.CameraTarget = cameraTarget;
            DirtyField(terminal.Owner, terminal.Comp, nameof(DropshipTerminalWeaponsComponent.CameraTarget));

            if (terminal.Comp.Offset != Vector2i.Zero && !HasComp<DropshipLingeringTargetComponent>(cameraTarget))
            {
                terminal.Comp.Offset = Vector2i.Zero;
                DirtyField(terminal.Owner, terminal.Comp, nameof(DropshipTerminalWeaponsComponent.Offset));
            }

            AddPvsActors(terminal);
        }

        if (selectionChanged && _dropship.TryGetGridDropship(terminal, out var dropship))
        {
            var ev = new DropshipTargetChangedEvent(target);
            foreach (var attachmentPoint in dropship.Comp.AttachmentPoints)
            {
                RaiseLocalEvent(attachmentPoint, ev);
            }
        }

        if (EnsureTargetEye(terminal, cameraTarget) is { } eye)
        {
            _eye.SetOffset(eye, terminal.Comp.Offset);
            _eye.SetDrawLight(eye, !terminal.Comp.NightVision);
        }

        RefreshWeaponsUI(terminal);
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _nextId = 1;
    }

    private void OnFlareSignalIgnition(Entity<FlareSignalComponent> ent, ref IgnitionEvent args)
    {
        if (args.Ignite)
            return;

        if (HasComp<PhysicsComponent>(ent))
            _physics.SetBodyType(ent, BodyType.Dynamic);
        RemCompDeferred<DropshipTargetComponent>(ent);
    }

    private void OnFlareSignalPickupAttempt(Entity<FlareSignalComponent> ent, ref GettingPickedUpAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (IsFlareLit(ent))
            args.Cancel();
    }

    private void OnFlareSignalExamined(Entity<FlareSignalComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(FlareSignalComponent)))
        {
            if (TryComp(ent, out ExpendableLightComponent? expendable) && expendable.CurrentState != ExpendableLightState.Dead)
            {
                args.PushMarkup(Loc.GetString("rmc-laser-designator-signal-flare-examine"));
            }
        }
    }

    private void OnFlareSignalDropped(Entity<FlareSignalComponent> ent, ref DroppedEvent args)
    {
        if (!IsFlareLit(ent))
            return;

        StartTrackingActiveFlare(ent, args.User);
    }

    private void OnFlareSignalThrown(Entity<FlareSignalComponent> ent, ref ThrownEvent args)
    {
        if (!IsFlareLit(ent))
            return;

        StartTrackingActiveFlare(ent, args.User);
    }

    private void OnFlareSignalStopThrow(Entity<FlareSignalComponent> ent, ref StopThrowEvent args)
    {
        if (HasComp<DropshipTargetComponent>(ent))
            _physics.SetBodyType(ent, BodyType.Static);
    }

    private void OnFlareSignalContainerGettingInsertedAttempt(Entity<FlareSignalComponent> ent, ref ContainerGettingInsertedAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (IsFlareLit(ent))
            args.Cancel();
    }

    private void OnFlareSignalGrenadeContentThrown(Entity<FlareSignalComponent> ent, ref GrenadeContentThrownEvent args)
    {
        if (!TryComp(args.Source, out ProjectileComponent? projectile))
            return;

        if (EnsureComp(ent, out ActiveFlareSignalComponent active))
            return;

        var id = ComputeNextId();
        var abbreviation = Loc.GetString("rmc-laser-designator-target-abbreviation", ("id", id));
        if (projectile.Shooter != null)
            abbreviation = GetUserAbbreviation(projectile.Shooter.Value, id);

        active.Abbreviation = abbreviation;
        active.StartTrackingFrom = _timing.CurTime + ent.Comp.ActivationDelay;
        Dirty(ent, active);

        if (projectile.Weapon != null)
        {
            if (TryComp(projectile.Weapon, out RMCAirShotComponent? airShot))
            {
                airShot.LastFlareId = abbreviation;
                Dirty(projectile.Weapon.Value, airShot);
            }
        }

        _physics.SetBodyType(ent, BodyType.Static);
    }

    private void OnActiveFlareExamined(Entity<DropshipTargetComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.Abbreviation is { } id)
            args.PushMarkup(Loc.GetString("rmc-laser-designator-signal-flare-examine-id", ("id", id)));
    }

    private void OnTerminalMapInit(Entity<DropshipTerminalWeaponsComponent> ent, ref MapInitEvent args)
    {
        if (_net.IsClient)
            return;

        ent.Comp.Targets.Clear();
        ent.Comp.UnreadTargets.Clear();
        ent.Comp.Medevacs.Clear();
        ent.Comp.Fultons.Clear();
        var targets = EntityQueryEnumerator<DropshipTargetComponent>();
        while (targets.MoveNext(out var uid, out var target))
        {
            if (HasComp<DropshipLingeringTargetComponent>(uid))
                continue;

            var entry = RefreshTargetEntry((uid, target));
            GetTargetList(ent.Comp, entry.Source).Add(entry);
        }

        foreach (var target in ent.Comp.Targets)
        {
            ent.Comp.UnreadTargets.Add(target.Id);
        }

        Dirty(ent);
    }

    private TargetEnt RefreshTargetEntry(Entity<DropshipTargetComponent> target)
    {
        var source = DropshipTargetSource.Other;
        if (HasComp<MedevacStretcherComponent>(target))
            source = DropshipTargetSource.Medevac;
        else if (HasComp<RMCActiveFultonComponent>(target))
            source = DropshipTargetSource.Fulton;
        else if (HasComp<LaserDesignatorTargetComponent>(target))
            source = DropshipTargetSource.Laser;
        else if (HasComp<FlareSignalComponent>(target))
            source = DropshipTargetSource.Flare;
        else if (HasComp<PlantedFlagComponent>(target))
            source = DropshipTargetSource.Jima;

        var casAllowed = target.Comp.IsTargetableByWeapons && _area.CanCAS(TransformSystem.GetMoverCoordinates(target).SnapToGrid(EntityManager));
        if (source == DropshipTargetSource.Flare && IsFlareLit(target) && TryComp(target, out AppearanceComponent? appearance))
            _appearance.SetData(target, SignalFlareVisuals.BeaconState, CasDebug || casAllowed, appearance);

        var status = DropshipTargetStatus.Available;
        if (!IsValidTarget(target.AsNullable()))
            status = target.Comp.IsTargetableByWeapons ? DropshipTargetStatus.OutsideArea : DropshipTargetStatus.CameraOnly;
        else if (!casAllowed)
            status = DropshipTargetStatus.DirectFireBlocked;

        return new TargetEnt(GetNetEntity(target), target.Comp.Abbreviation, source, status);
    }

    private static List<TargetEnt> GetTargetList(DropshipTerminalWeaponsComponent terminal, DropshipTargetSource source)
    {
        return source switch
        {
            DropshipTargetSource.Medevac => terminal.Medevacs,
            DropshipTargetSource.Fulton => terminal.Fultons,
            _ => terminal.Targets,
        };
    }

    private void OnRoofingChanged(ref RoofingEntityChangedEvent ev)
    {
        if (_net.IsClient || !TryComp(ev.Roof, out RoofingEntityComponent? roof))
            return;

        // Check an extra tile since CAS uses the center of the target's tile
        _roofTargets.Clear();
        _entityLookup.GetEntitiesInRange(TransformSystem.GetMoverCoordinates(ev.Roof), roof.Range + 1, _roofTargets);
        foreach (var target in _roofTargets)
        {
            if (!target.Comp.IsTargetableByWeapons || HasComp<DropshipLingeringTargetComponent>(target))
                continue;

            var entry = RefreshTargetEntry(target);
            var terminals = EntityQueryEnumerator<DropshipTerminalWeaponsComponent>();
            while (terminals.MoveNext(out var uid, out var terminal))
            {
                var index = terminal.Targets.FindIndex(t => t.Id == entry.Id);
                if (index < 0 || terminal.Targets[index] == entry)
                    continue;

                terminal.Targets[index] = entry;
                DirtyField(uid, terminal, nameof(DropshipTerminalWeaponsComponent.Targets));
            }
        }
    }

    private void OnTerminalBUIOpened(Entity<DropshipTerminalWeaponsComponent> ent, ref BoundUIOpenedEvent args)
    {
        AddPvs(ent, args.Actor);
        UpdateUnreadTargets(ent);
    }

    private void OnTerminalBUIClosed(Entity<DropshipTerminalWeaponsComponent> ent, ref BoundUIClosedEvent args)
    {
        RemovePvs(ent, args.Actor);
    }

    private void OnDropshipTargetMapInit(Entity<DropshipTargetComponent> ent, ref MapInitEvent args)
    {
        if (_net.IsClient || HasComp<DropshipLingeringTargetComponent>(ent))
            return;

        var entry = RefreshTargetEntry(ent);
        var terminals = EntityQueryEnumerator<DropshipTerminalWeaponsComponent>();
        while (terminals.MoveNext(out var uid, out var terminal))
        {
            var targets = GetTargetList(terminal, entry.Source);
            if (targets.Any(t => t.Id == entry.Id))
                continue;

            targets.Add(entry);
            if (targets == terminal.Targets)
            {
                DirtyField(uid, terminal, nameof(DropshipTerminalWeaponsComponent.Targets));
                UpdateUnreadTargets((uid, terminal), entry.Id);
            }
            else if (targets == terminal.Medevacs)
                DirtyField(uid, terminal, nameof(DropshipTerminalWeaponsComponent.Medevacs));
            else
                DirtyField(uid, terminal, nameof(DropshipTerminalWeaponsComponent.Fultons));
        }

        if (!TryComp(ent, out MetaDataComponent? metaData) || metaData.EntityPrototype == null)
            return;

        var prototype = metaData.EntityPrototype.ID;

        AddComp(ent, new RMCCameraComponent
        {
            Id = prototype,
            Rename = false,
            NameOverride = $"{Name(ent)} [{ent.Comp.Abbreviation}]",
        }, true);

        _rmcCamera.RefreshCameras(prototype);
    }

    private void OnDropshipTargetUndeployed(Entity<DropshipTargetComponent> ent, ref EquipmentUnDeployedEvent args)
    {
        RemCompDeferred<DropshipTargetComponent>(ent);
    }

    private void OnDropshipTargetRemove<T>(Entity<DropshipTargetComponent> ent, ref T args)
    {
        if (_net.IsClient)
            return;

        var netUid = GetNetEntity(ent.Owner);
        var terminals = EntityQueryEnumerator<DropshipTerminalWeaponsComponent>();
        while (terminals.MoveNext(out var uid, out var terminal))
        {
            var selected = terminal.Target == netUid;
            var watching = terminal.CameraTarget == ent.Owner;
            if (selected || watching)
            {
                var lingeringTarget = watching ? CreateLingeringTarget((uid, terminal), ent) : null;
                var selectedTarget = selected ? GetNetEntity(lingeringTarget) : terminal.Target;
                var cameraTarget = watching ? lingeringTarget : terminal.CameraTarget;
                SetTerminalTargets((uid, terminal), selectedTarget, cameraTarget);
            }

            // The medevac or Fulton component may already be gone
            var removedSignal = terminal.Targets.RemoveAll(t => t.Id == netUid) > 0;
            if (removedSignal)
                DirtyField(uid, terminal, nameof(DropshipTerminalWeaponsComponent.Targets));
            else if (terminal.Medevacs.RemoveAll(t => t.Id == netUid) > 0)
                DirtyField(uid, terminal, nameof(DropshipTerminalWeaponsComponent.Medevacs));
            else if (terminal.Fultons.RemoveAll(t => t.Id == netUid) > 0)
                DirtyField(uid, terminal, nameof(DropshipTerminalWeaponsComponent.Fultons));
            else
                continue;

            if (ClampPages(terminal, ref terminal.ScreenOne))
                DirtyField(uid, terminal, nameof(DropshipTerminalWeaponsComponent.ScreenOne));
            if (ClampPages(terminal, ref terminal.ScreenTwo))
                DirtyField(uid, terminal, nameof(DropshipTerminalWeaponsComponent.ScreenTwo));

            if (removedSignal)
                UpdateUnreadTargets((uid, terminal), removed: netUid);
        }

        if (TryComp(ent.Owner, out MetaDataComponent? metaData) && metaData.EntityPrototype != null)
        {
            RemComp<RMCCameraComponent>(ent.Owner);
            RemComp<EyeComponent>(ent.Owner);
        }

        foreach (var (_, eye) in ent.Comp.Eyes)
        {
            QueueDel(eye);
        }
    }

    private EntityUid? CreateLingeringTarget(Entity<DropshipTerminalWeaponsComponent> terminal, Entity<DropshipTargetComponent> target)
    {
        if (!_net.IsServer || HasComp<DropshipLingeringTargetComponent>(target) ||
            !target.Comp.Eyes.TryGetValue(terminal, out var eye) || TerminatingOrDeleted(eye))
            return null;

        var coordinates = TransformSystem.GetMoverCoordinates(target);
        if (TerminatingOrDeleted(coordinates.EntityId))
            return null;

        var proxy = SpawnAttachedTo(null, coordinates);
        EnsureComp<DropshipLingeringTargetComponent>(proxy);
        var proxyTarget = EnsureComp<DropshipTargetComponent>(proxy);
        proxyTarget.Abbreviation = target.Comp.Abbreviation;
        proxyTarget.IsTargetableByWeapons = false;
        proxyTarget.Eyes[terminal] = eye;
        Dirty(proxy, proxyTarget);

        var despawn = EnsureComp<TimedDespawnComponent>(proxy);
        despawn.Lifetime = (float) terminal.Comp.LingeringCameraDuration.TotalSeconds;

        // The eye is a child of the disappearing target. Keep it alive on the proxy.
        TransformSystem.SetParent(eye, proxy);
        if (TryComp(eye, out DropshipTargetEyeComponent? eyeTarget))
        {
            eyeTarget.Target = proxy;
            Dirty(eye, eyeTarget);
        }

        target.Comp.Eyes.Remove(terminal);
        Dirty(target);
        return proxy;
    }

    private void OnDropshipTargetEyeRemove<T>(Entity<DropshipTargetEyeComponent> ent, ref T args)
    {
        if (TerminatingOrDeleted(ent.Comp.Target) ||
            !TryComp(ent.Comp.Target, out DropshipTargetComponent? target))
        {
            return;
        }

        _targetsToRemove.Clear();
        foreach (var (terminal, eye) in target.Eyes)
        {
            if (eye == ent.Owner)
                _targetsToRemove.Add(terminal);
        }

        foreach (var remove in _targetsToRemove)
        {
            target.Eyes.Remove(remove);
        }
    }

    private void OnAmmoExamined(Entity<DropshipAmmoComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(DropshipAmmoComponent)))
        {
            args.PushText(Loc.GetString("rmc-dropship-ammo-examine", ("rounds", ent.Comp.Rounds)));
        }
    }

    private void OnAmmoInteract(Entity<DropshipAmmoComponent> ent, ref PowerLoaderInteractEvent args)
    {
        if (args.Handled)
            return;

        // TODO RMC14 make this a whitelist check, not an id check
        if (TryComp(args.Target, out DropshipWeaponPointComponent? point) &&
            _container.TryGetContainer(args.Target, point.WeaponContainerSlotId, out var container) &&
            container.ContainedEntities.TryFirstOrNull(out var weapon) &&
            ent.Comp.Weapon.Id != Prototype(weapon.Value)?.ID)
        {
            args.Handled = true;
            foreach (var buckled in args.Buckled)
            {
                _popup.PopupClient(Loc.GetString("rmc-power-loader-wrong-weapon"), args.Target, buckled, PopupType.SmallCaution);
            }

            return;
        }

        if (!TryComp<DropshipAmmoComponent>(args.Target, out var otherAmmo))
            return;

        args.Handled = true;

        if (ent.Comp.AmmoType != otherAmmo.AmmoType)
        {
            foreach (var buckled in args.Buckled)
            {
                _popup.PopupClient(Loc.GetString("rmc-power-loader-wrong-ammo"), args.Target, buckled, PopupType.SmallCaution);
            }

            return;
        }

        if (otherAmmo.Rounds == otherAmmo.MaxRounds)
        {
            foreach (var buckled in args.Buckled)
            {
                _popup.PopupClient(Loc.GetString("rmc-power-loader-full-ammo", ("ammo", args.Target)), args.Target, buckled, PopupType.SmallCaution);
            }

            return;
        }

        var roundsToFill = Math.Min(ent.Comp.Rounds, otherAmmo.MaxRounds - otherAmmo.Rounds);

        ent.Comp.Rounds -= roundsToFill;
        otherAmmo.Rounds += roundsToFill;

        _appearance.SetData(ent, DropshipAmmoVisuals.Fill, ent.Comp.Rounds);
        _appearance.SetData(args.Target, DropshipAmmoVisuals.Fill, otherAmmo.Rounds);

        Dirty(ent);
        Dirty(args.Target, otherAmmo);

        if (ent.Comp.Rounds <= 0)
        {
            if (_net.IsServer)
                QueueDel(args.Used);

            _container.TryRemoveFromContainer(args.Used, true);
            _powerloader.TrySyncHands(args.PowerLoader);
        }

        foreach (var buckled in args.Buckled)
        {
            _popup.PopupClient(Loc.GetString("rmc-power-loader-transfer-ammo", ("rounds", roundsToFill), ("ammo", args.Target)), args.Target, buckled);
        }
    }

    private void OnWeaponsChangeScreenMsg(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsChangeScreenMsg args)
    {
        if (!Enum.IsDefined(args.Screen))
            return;

        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        if (screen.ViewingMissionId == null && args.Screen is FireMissionView or FireMissionEdit or FireMissionDelete)
            return;

        screen.State = args.Screen;

        if (args.Screen == StrikeWeapon)
            screen.Weapon = null;

        DirtyScreen(ent, args.First);
    }

    private void OnWeaponsQuickModeMsg(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsQuickModeMsg args)
    {
        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        if (screen.State is not (Target or Strike or StrikeWeapon))
            return;

        screen.QuickMode = args.Enabled;
        screen.State = Target;

        DirtyScreen(ent, args.First);
    }

    private void OnWeaponsChooseWeaponMsg(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsChooseWeaponMsg args)
    {
        if (!TryGetEntity(args.Weapon, out var weapon) ||
            !_dropship.IsWeaponAttached(weapon.Value))
        {
            if (HasComp<RMCEquipmentDeployerComponent>(weapon))
            {
                var point = Transform(GetEntity(args.Weapon)).ParentUid;
                SetScreenUtility<RMCEquipmentDeployerComponent>(ent, args.First, EquipmentDeployer, GetNetEntity(point));
            }
            return;
        }

        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        if (screen.State == FireMissionEdit)
            screen.EditorWeapon = args.Weapon;
        else
        {
            screen.Weapon = args.Weapon;
            screen.FireMissionId = null;

            if (screen.State == Equip)
                screen.State = SelectingWeapon;
            else if (screen.State == StrikeWeapon)
                screen.State = Target;
        }

        DirtyScreen(ent, args.First);
    }

    private void OnWeaponsChooseMedevacMsg(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsChooseMedevacMsg args)
    {
        SetScreenUtility<MedevacComponent>(ent, args.First, Medevac);
    }

    private void OnWeaponsChooseFultonMsg(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsChooseFultonMsg args)
    {
        SetScreenUtility<RMCFultonComponent>(ent, args.First, Fulton);
    }

    private void OnWeaponsChooseParaDropMsg(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsChooseParaDropMsg args)
    {
        SetScreenUtility<RMCParaDropComponent>(ent, args.First, Paradrop);
    }

    private void OnWeaponsChooseSpotlightMsg(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsChooseSpotlightMsg args)
    {
        SetScreenUtility<DropshipSpotlightComponent>(ent, args.First, Spotlight, args.Slot);
    }

    private void OnWeaponsChooseEquipmentDeployerMsg(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsChooseEquipmentDeployerMsg args)
    {
        SetScreenUtility<RMCEquipmentDeployerComponent>(ent, args.First, EquipmentDeployer, args.Slot);
    }

    private void OnWeaponsChooseLaunchBayMsg(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsChooseLaunchBayMsg args)
    {
        SetScreenUtility<RMCOrbitalDeployerComponent>(ent, args.First, Launch, args.Slot);
    }

    private void OnWeaponsFireMsg(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsFireMsg args)
    {
        if (_net.IsClient)
            return;

        var actor = args.Actor;
        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        if (screen.State is StrikeWeapon or StrikeFireMission)
            return;

        // Try to start a fire mission if one is selected.
        if (screen.FireMissionId is { } missionId)
        {
            if (!_dropship.TryGetGridDropship(ent, out var dropship))
                return;

            if (!TryGetValidTarget(ent, out var missionTarget))
                return;

            foreach (var fireMission in ent.Comp.FireMissions)
            {
                if (fireMission.Id != missionId)
                    continue;

                TryStartFireMission(ent, dropship, missionTarget, actor, fireMission);
                break;
            }
            return;
        }

        if (screen.Weapon is not { } netWeapon)
        {
            var msg = Loc.GetString("rmc-dropship-weapons-fire-no-weapon");
            _popup.PopupCursor(msg, actor, PopupType.SmallCaution);
            return;
        }

        if (!TryGetEntity(netWeapon, out var weapon) ||
            !TryComp(weapon, out DropshipWeaponComponent? weaponComp))
        {
            screen.Weapon = null;
            DirtyScreen(ent, args.First);
            return;
        }

        if (!TryGetValidTarget(ent, out var target))
            return;

        if (!CasDebug && weaponComp.Skills != null && !_skills.HasSkills(actor, weaponComp.Skills))
        {
            var msg = Loc.GetString("rmc-laser-designator-not-skilled");
            _popup.PopupCursor(msg, actor);
            return;
        }

        var time = _timing.CurTime;
        if (time < weaponComp.NextFireAt)
        {
            var msg = Loc.GetString("rmc-dropship-weapons-fire-cooldown", ("weapon", weapon));
            _popup.PopupCursor(msg, actor);
            return;
        }

        var coordinates = TransformSystem.GetMoverCoordinates(target);
        TryFireWeapon(weapon.Value, coordinates, DropshipWeaponStrikeType.Direct, actor, terminalComp: ent.Comp, weaponComp: weaponComp);
    }

    private void OnDropshipWeaponOnSpawnFire(Entity<ActivateDropshipWeaponOnSpawnComponent> active, ref MapInitEvent args)
    {
        if (_net.IsClient || !TryComp<DropshipAmmoComponent>(active, out var ammo))
            return;

        var time = _timing.CurTime;

        var spawnTarget = TransformSystem.GetMoverCoordinates(active).SnapToGrid(EntityManager);
        if (ammo.Explosion != null && HasNonDeletableWallOnTile(spawnTarget))
            spawnTarget = FindAlternateLandingTile(spawnTarget, spawnTarget, 3);

        var inFlight = Spawn(null, MapCoordinates.Nullspace);
        var inFlightComp = new AmmoInFlightComponent
        {
            Target = spawnTarget,
            MarkerAt = time + ClampTravelTime(ammo.TravelTime),
            ShotsLeft = ammo.RoundsPerShot,
            ShotsPerVolley = ammo.ShotsPerVolley,
            Damage = ammo.Damage,
            ArmorPiercing = ammo.ArmorPiercing,
            BulletSpread = ammo.BulletSpread,
            SoundTravelTime = ammo.SoundTravelTime,
            SoundMarker = ammo.SoundMarker,
            SoundGround = ammo.SoundGround,
            SoundImpact = ammo.SoundImpact,
            SoundWarning = ammo.SoundWarning,
            MarkerWarning = ammo.MarkerWarning,
            WarningMarkerAt = time + ammo.MarkerDuration,
            ImpactEffects = ammo.ImpactEffects,
            Explosion = ammo.Explosion,
            Implosion = ammo.Implosion,
            Fire = ammo.Fire,
            SoundEveryShots = ammo.SoundEveryShots,
        };

        AddComp(inFlight, inFlightComp, true);
        QueueDel(active);
    }

    private void OnWeaponsNightVisionMsg(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsNightVisionMsg args)
    {
        if (_net.IsClient)
            return;

        ent.Comp.NightVision = args.On;
        Dirty(ent);

        if (EnsureTargetEye(ent, ent.Comp.CameraTarget) is { } target)
            _eye.SetDrawLight(target, !ent.Comp.NightVision);
    }

    private void OnWeaponsExitMsg(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsExitMsg args)
    {
        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        screen.State = Main;

        DirtyScreen(ent, args.First);
    }

    private void OnWeaponsCancelMsg(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsCancelMsg args)
    {
        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        screen.State = screen.State switch
        {
            Strike or StrikeWeapon or StrikeFireMission or StrikeVector => Target,
            _ => screen.State,
        };

        DirtyScreen(ent, args.First);
    }

    private void OnWeaponsAdjustOffset(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsAdjustOffsetMsg args)
    {
        if (!args.Direction.IsCardinal())
            return;

        if (_dropship.TryGetGridDropship(ent, out var dropship) &&
            _fireMission.HasActiveFireMission(dropship))
            return;

        var adjust = args.Direction.ToIntVec();
        var newOffset = ent.Comp.Offset + adjust;
        var limit = ent.Comp.OffsetLimit;
        newOffset = new Vector2i(
            Math.Clamp(newOffset.X, -limit.X, limit.X),
            Math.Clamp(newOffset.Y, -limit.Y, limit.Y)
        );

        ent.Comp.Offset = newOffset;

        if (EnsureTargetEye(ent, ent.Comp.CameraTarget) is { } target)
            _eye.SetOffset(target, ent.Comp.Offset);

        Dirty(ent);
        RefreshWeaponsUI(ent);
    }

    private void OnWeaponsResetOffset(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsResetOffsetMsg args)
    {
        if (_dropship.TryGetGridDropship(ent, out var dropship) &&
            _fireMission.HasActiveFireMission(dropship))
            return;

        ent.Comp.Offset = Vector2i.Zero;

        if (EnsureTargetEye(ent, ent.Comp.CameraTarget) is { } target)
            _eye.SetOffset(target, ent.Comp.Offset);

        Dirty(ent);
        RefreshWeaponsUI(ent);
    }

    private void OnSetPage(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsSetPageMsg args)
    {
        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        var page = Math.Max(0, args.Page);
        switch (args.List)
        {
            case DropshipWeaponsList.Targets:
                if (screen.Search == null)
                    screen.TargetPage = page;
                else
                    screen.SearchPage = page;
                break;
            case DropshipWeaponsList.Medevac:
                screen.MedevacPage = page;
                break;
            case DropshipWeaponsList.Fulton:
                screen.FultonPage = page;
                break;
            case DropshipWeaponsList.FireMissions:
                screen.MissionPage = page;
                break;
            case DropshipWeaponsList.StrikeMissions:
                screen.StrikePage = page;
                break;
            default:
                return;
        }

        ClampPages(ent.Comp, ref screen);
        DirtyScreen(ent, args.First);
    }

    private void OnFilterTargets(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsFilterMsg args)
    {
        if (args.Search is { Length: > MaxSearchLength } ||
            args.Source is not (null or DropshipTargetSource.Laser or DropshipTargetSource.Flare or DropshipTargetSource.Jima))
            return;

        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        if (args.Search == null)
        {
            screen.Filter = args.Source;
            screen.TargetPage = 0;
        }

        screen.Search = string.IsNullOrEmpty(args.Search) ? null : args.Search;
        screen.SearchPage = 0;
        DirtyScreen(ent, args.First);
    }

    private void DirtyScreen(Entity<DropshipTerminalWeaponsComponent> ent, bool first)
    {
        if (first)
            DirtyField(ent.Owner, ent.Comp, nameof(DropshipTerminalWeaponsComponent.ScreenOne));
        else
            DirtyField(ent.Owner, ent.Comp, nameof(DropshipTerminalWeaponsComponent.ScreenTwo));

        UpdateUnreadTargets(ent);
        RefreshWeaponsUI(ent);
    }

    public static bool ShowsSignals(DropshipTerminalWeaponsScreen state)
    {
        return state is Target or Strike or StrikeWeapon or StrikeFireMission or StrikeVector;
    }

    private void UpdateUnreadTargets(Entity<DropshipTerminalWeaponsComponent> ent, NetEntity? added = null, NetEntity? removed = null)
    {
        if (_net.IsClient && !_timing.InPrediction)
            return;

        var unread = ent.Comp.UnreadTargets;
        var previousCount = unread.Count;
        if (added is { } newTarget)
            unread.Add(newTarget);
        if (removed is { } oldTarget)
            unread.Remove(oldTarget);

        if (unread.Count > 0 && _ui.IsUiOpen(ent.Owner, DropshipTerminalWeaponsUi.Key))
        {
            MarkPageRead(ent.Comp.ScreenOne);
            MarkPageRead(ent.Comp.ScreenTwo);
        }

        if (unread.Count != previousCount)
            DirtyField(ent.Owner, ent.Comp, nameof(DropshipTerminalWeaponsComponent.UnreadTargets));

        void MarkPageRead(Screen screen)
        {
            if (unread.Count == 0 || !ShowsSignals(screen.State))
                return;

            var search = NormalizeSearch(screen.Search);
            var page = screen.Search == null ? screen.TargetPage : screen.SearchPage;
            var start = page * TargetsPerPage;
            var index = 0;
            foreach (var target in ent.Comp.Targets)
            {
                if (!MatchesTarget(target, screen.Filter, search))
                    continue;

                if (index++ < start)
                    continue;

                unread.Remove(target.Id);
                if (index == start + TargetsPerPage || unread.Count == 0)
                    break;
            }
        }
    }

    private static bool ClampPages(DropshipTerminalWeaponsComponent terminal, ref Screen screen)
    {
        var previous = screen;
        if (screen.TargetPage > 0)
        {
            var count = screen.Filter == null ? terminal.Targets.Count : CountTargets(terminal.Targets, screen.Filter, null);
            screen.TargetPage = Math.Min(screen.TargetPage, Math.Max(0, count - 1) / TargetsPerPage);
        }

        if (screen.SearchPage > 0)
        {
            var count = CountTargets(terminal.Targets, null, screen.Search);
            screen.SearchPage = Math.Min(screen.SearchPage, Math.Max(0, count - 1) / TargetsPerPage);
        }

        screen.MedevacPage = Math.Min(screen.MedevacPage, Math.Max(0, terminal.Medevacs.Count - 1) / TargetsPerPage);
        screen.FultonPage = Math.Min(screen.FultonPage, Math.Max(0, terminal.Fultons.Count - 1) / TargetsPerPage);
        screen.MissionPage = Math.Min(screen.MissionPage, Math.Max(0, terminal.FireMissions.Count - 1) / MissionsPerPage);
        screen.StrikePage = Math.Min(screen.StrikePage, Math.Max(0, terminal.FireMissions.Count - 1) / StrikeMissionsPerPage);
        return screen != previous;
    }

    private static int CountTargets(List<TargetEnt> targets, DropshipTargetSource? filter, string? search)
    {
        search = NormalizeSearch(search);
        var count = 0;
        foreach (var target in targets)
        {
            if (MatchesTarget(target, filter, search))
                count++;
        }

        return count;
    }

    public static string? NormalizeSearch(string? search)
    {
        return search?.Trim().Replace("-", "");
    }

    public static bool MatchesTarget(TargetEnt target, DropshipTargetSource? filter, string? search)
    {
        if (search == null)
            return filter == null || target.Source == filter;

        return target.Name.Replace("-", "").Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    private void OnWeaponsTargetsSelect(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsTargetsSelectMsg args)
    {
        if (!TryGetEntity(args.Target, out var target) ||
            !HasComp<DropshipTargetComponent>(target))
        {
            RefreshWeaponsUI(ent);
            return;
        }

        TrySelectTarget(ent, target.Value);
    }

    private void OnWeaponsMedevacSelect(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsMedevacSelectMsg args)
    {
        if (!TryGetEntity(args.Target, out var target) ||
            !HasComp<MedevacStretcherComponent>(target))
        {
            RefreshWeaponsUI(ent);
            return;
        }

        if (TrySelectTarget(ent, target.Value))
            _popup.PopupClient("You move your dropship above the selected stretcher's beacon. You can now manually activate the medevac system to hoist the patient up.", args.Actor);
    }

    private void OnWeaponsFultonSelect(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsFultonSelectMsg args)
    {
        if (_net.IsClient)
            return;

        if (!TryGetEntity(args.Target, out var target) ||
            !HasComp<RMCActiveFultonComponent>(target))
        {
            RefreshWeaponsUI(ent);
            return;
        }

        if (!_dropship.TryGetGridDropship(ent, out var dropship) ||
            dropship.Comp.AttachmentPoints.Count == 0)
        {
            return;
        }

        foreach (var point in dropship.Comp.AttachmentPoints)
        {
            if (!TryComp(point, out DropshipUtilityPointComponent? utilityComp) ||
                !_container.TryGetContainer(point, utilityComp.UtilitySlotId, out var container) ||
                container.ContainedEntities.Count == 0)
            {
                continue;
            }

            var contained = container.ContainedEntities[0];
            if (!HasComp<RMCFultonComponent>(contained))
                continue;

            if (TryComp(contained, out DropshipUtilityComponent? utility) &&
                !_dropshipUtility.IsActivatable((contained, utility), args.Actor, out var popup))
            {
                _popup.PopupCursor(popup, args.Actor);
                continue;
            }

            RemComp<DropshipTargetComponent>(target.Value);
            RemCompDeferred<RMCActiveFultonComponent>(target.Value);
            TransformSystem.PlaceNextTo(target.Value, point);
            RefreshWeaponsUI(ent);
            return;
        }

        RefreshWeaponsUI(ent);
    }

    private void OnWeaponsParaDropSelect(Entity<DropshipTerminalWeaponsComponent> ent, ref DropShipTerminalWeaponsParaDropTargetSelectMsg args)
    {
        if (!_timing.IsFirstTimePredicted)
            return;

        if (ent.Comp.Target == null)
        {
            if (_net.IsClient)
            {
                var msg = Loc.GetString("rmc-dropship-paradrop-lock-no-target");
                _popup.PopupCursor(msg, args.Actor, PopupType.SmallCaution);
            }

            RefreshWeaponsUI(ent);
            return;
        }

        if (!_dropship.TryGetGridDropship(ent, out var dropship) ||
            dropship.Comp.AttachmentPoints.Count == 0)
            return;

        // Only select a target while travelling
        if (!CasDebug)
        {
            if (!TryComp(dropship, out FTLComponent? ftl) ||
                ftl.State != FTLState.Travelling)
            {
                if (_net.IsClient)
                {
                    var msg = Loc.GetString("rmc-dropship-paradrop-lock-target-not-flying");
                    _popup.PopupCursor(msg, args.Actor, PopupType.SmallCaution);
                }

                return;
            }
        }

        if (!TryGetValidTarget(ent, out var target))
            return;

        var coordinates = TransformSystem.GetMoverCoordinates(target);

        // Can't drop underground
        if (!CasDebug)
        {
            if (!_area.CanCAS(coordinates))
            {
                if (_net.IsClient)
                {
                    var msg = Loc.GetString("rmc-laser-designator-not-cas");
                    _popup.PopupCursor(msg, args.Actor);
                }

                return;
            }
        }

        // Open the doors so people can jump out
        if (args.On)
        {
            var enumerator = Transform(dropship).ChildEnumerator;
            while (enumerator.MoveNext(out var child))
            {
                if (!TryComp(child, out DoorComponent? door) ||
                    door.Location != DoorLocation.Aft ||
                    !TryComp(child, out DoorBoltComponent? doorBolt) ||
                    door.State == DoorState.Open)
                    continue;

                _door.StartOpening(child);
                _door.TrySetBoltDown((child, doorBolt), true);
            }

            var paraDrop = EnsureComp<ActiveParaDropComponent>(dropship);
            paraDrop.DropTarget = target;
            Dirty(dropship, paraDrop);
        }
        else
        {
            RemComp<ActiveParaDropComponent>(dropship);
        }

        RefreshWeaponsUI(ent);
    }

    private void OnWeaponsSpotlightSelect(Entity<DropshipTerminalWeaponsComponent> ent,
        ref DropShipTerminalWeaponsSpotlightToggleMsg args)
    {
        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        var selectedSystem = GetEntity(screen.System);

        if (!_dropship.TryGetGridDropship(ent, out var dropship) ||
            dropship.Comp.AttachmentPoints.Count == 0)
            return;

        if (!TryComp(selectedSystem, out DropshipSpotlightComponent? spotlight))
            return;

        var systemPoint = Transform(selectedSystem.Value).ParentUid;
        _pointLight.SetEnabled(systemPoint, args.On);
        _appearance.SetData(systemPoint, DropshipUtilityVisuals.State, args.On ? SpotlightState + "on" : SpotlightState + "off");
        spotlight.Enabled = args.On;

        Dirty(ent);
        RefreshWeaponsUI(ent);
    }

    private void OnEquipmentDeploy(Entity<DropshipTerminalWeaponsComponent> ent,
        ref DropShipTerminalWeaponsEquipmentDeployToggleMsg args)
    {
        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        var selectedSystem = GetEntity(screen.System);
        if (!_dropship.TryGetGridDropship(ent, out var dropship) ||
            dropship.Comp.AttachmentPoints.Count == 0)
            return;

        if (selectedSystem == null || !_equipmentDeployer.TryGetContainer(selectedSystem.Value, out var container))
            return;

        var deployOffset = new Vector2();
        var rotationOffset = 0f;
        if (TryComp(selectedSystem, out DropshipWeaponPointComponent? weaponPoint))
        {
            _equipmentDeployer.TryGetOffset(container.ContainedEntities[0],
                out deployOffset,
                out rotationOffset,
                weaponPoint.Location);
        }

        _equipmentDeployer.TryDeploy(container.ContainedEntities[0], args.Deploy, deployOffset, rotationOffset, user: args.Actor);
        RefreshWeaponsUI(ent);
    }

    private void OnEquipmentToggleAutoDeploy(Entity<DropshipTerminalWeaponsComponent> ent,
        ref DropShipTerminalWeaponsEquipmentAutoDeployToggleMsg args)
    {
        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        var selectedSystem = GetEntity(screen.System);
        if (!_dropship.TryGetGridDropship(ent, out var dropship) ||
            dropship.Comp.AttachmentPoints.Count == 0)
            return;

        if (selectedSystem == null || !_equipmentDeployer.TryGetContainer(selectedSystem.Value, out var container))
            return;

        _equipmentDeployer.SetAutoDeploy(container.ContainedEntities[0], args.AutoDeploy);
        RefreshWeaponsUI(ent);
    }

    private void OnWeaponsLaunchOrdnance(Entity<DropshipTerminalWeaponsComponent> ent, ref DropShipTerminalWeaponsLaunchOrdnanceMsg args)
    {
        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        var selectedSystem = GetEntity(screen.System);

        if (!_dropship.TryGetGridDropship(ent, out var dropship) ||
            dropship.Comp.AttachmentPoints.Count == 0)
            return;

        if (!TryGetEntity(ent.Comp.Target, out var selected))
            return;

        var target = selected.Value;
        if (!CasDebug)
        {
            if (!IsValidTarget(target))
                return;

            if (!TryComp(dropship, out FTLComponent? ftl) ||
                ftl.State != FTLState.Travelling)
            {
                if (_net.IsClient)
                {
                    var msg = Loc.GetString("rmc-dropship-launch-bay-fire-not-flying");
                    _popup.PopupCursor(msg, args.Actor, PopupType.SmallCaution);
                }
                return;
            }

            if (!_area.CanCAS(target.ToCoordinates()))
            {
                var msg = Loc.GetString("rmc-laser-designator-not-cas");
                _popup.PopupCursor(msg, args.Actor);
                return;
            }
        }

        if (!TryComp(selectedSystem, out RMCOrbitalDeployerComponent? deployer))
            return;

        _orbitalDeploy.TryDeployFromDeployer(selectedSystem.Value, Transform(selectedSystem.Value).ParentUid, target, args.Actor, deployer);

        RefreshWeaponsUI(ent);
    }

    private void OnCreateFireMission(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsCreateFireMissionMsg args)
    {
        if (ent.Comp.FireMissions.Count >= ent.Comp.MaxFireMissions)
            return;

        var name = args.Name[..Math.Min(ent.Comp.MaxFireMissionNameLength, args.Name.Length)].Trim();
        if (name.Length == 0 || ent.Comp.FireMissions.Any(m => m.Name == name) ||
            !FireMissionData.IsValidLength(args.LengthTiles, ent.Comp.MaxTiming) ||
            !_dropship.TryGetGridDropship(ent, out _))
            return;

        var newFireMission = new FireMissionData(ent.Comp.NextFireMissionId++, name, args.LengthTiles, []);
        ent.Comp.FireMissions.Add(newFireMission);
        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        screen.MissionPage = (ent.Comp.FireMissions.Count - 1) / MissionsPerPage;
        Dirty(ent);

        RefreshWeaponsUI(ent);
    }

    private void OnViewFireMission(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsViewFireMissionMsg args)
    {
        var idToSelect = args.Id;
        if (ent.Comp.FireMissions.All(fm => fm.Id != idToSelect))
            return;

        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        screen.ViewingMissionId = idToSelect;
        screen.EditorWeapon = null;
        screen.State = FireMissionView;

        DirtyScreen(ent, args.First);
    }

    private void OnSetFireMissionLength(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsSetFireMissionLengthMsg args)
    {
        var screen = args.First ? ent.Comp.ScreenOne : ent.Comp.ScreenTwo;
        var missionId = args.MissionId;
        if (screen.State != FireMissionEdit || screen.ViewingMissionId != missionId ||
            !FireMissionData.IsValidLength(args.LengthTiles, ent.Comp.MaxTiming))
            return;

        var missions = ent.Comp.FireMissions;
        var index = missions.FindIndex(mission => mission.Id == missionId);
        if (index < 0 || missions[index].LengthTiles == args.LengthTiles)
            return;

        missions[index] = missions[index] with { LengthTiles = args.LengthTiles };
        Dirty(ent);
        RefreshWeaponsUI(ent);
    }

    private void OnEditFireMission(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsEditFireMissionMsg args)
    {
        var screen = args.First ? ent.Comp.ScreenOne : ent.Comp.ScreenTwo;
        if (screen.State != FireMissionEdit || screen.ViewingMissionId != args.MissionId || screen.EditorWeapon != args.Weapon)
            return;

        var missionId = args.MissionId;
        var missions = ent.Comp.FireMissions;
        var index = missions.FindIndex(m => m.Id == missionId);
        if (index < 0)
            return;

        var mission = missions[index];
        var weapon = args.Weapon;
        var step = args.Step;
        var existing = mission.WeaponOffsets.FindIndex(o => o.WeaponId == weapon && o.Step == step);
        int? previous = existing < 0 ? null : mission.WeaponOffsets[existing].Offset;
        if (previous == args.Offset)
            return;

        if (!IsOffsetEditValid(ent, mission, args, out var suspicious))
        {
            if (suspicious && _player.TryGetSessionByEntity(args.Actor, out var player))
                _chat.SendAdminAlert(Loc.GetString("rmc-dropship-firemission-invalid-value-admin-announcement", ("player", player)));
            return;
        }

        // Copy the offsets so predicted edits don't modify the last server state.
        var offsets = new List<WeaponOffsetData>(mission.WeaponOffsets.Count + 1);
        offsets.AddRange(mission.WeaponOffsets);
        if (args.Offset is { } offset)
        {
            var shot = new WeaponOffsetData(weapon, step, offset);
            if (existing >= 0)
                offsets[existing] = shot;
            else
            {
                // Keep the shots in step order so we can check the weapon's fire delay.
                var next = offsets.FindIndex(o => o.Step > step);
                offsets.Insert(next < 0 ? offsets.Count : next, shot);
            }
        }
        else
            offsets.RemoveAt(existing);

        missions[index] = mission with { WeaponOffsets = offsets };
        Dirty(ent);
        RefreshWeaponsUI(ent);
    }

    private void OnDeleteFireMission(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsDeleteFireMissionMsg args)
    {
        var screen = args.First ? ent.Comp.ScreenOne : ent.Comp.ScreenTwo;
        var missionId = args.MissionId;
        if (screen.State != FireMissionDelete || screen.ViewingMissionId != missionId ||
            ent.Comp.FireMissions.RemoveAll(m => m.Id == missionId) == 0)
            return;

        ClearMission(ref ent.Comp.ScreenOne, missionId);
        ClearMission(ref ent.Comp.ScreenTwo, missionId);
        ClampPages(ent.Comp, ref ent.Comp.ScreenOne);
        ClampPages(ent.Comp, ref ent.Comp.ScreenTwo);
        Dirty(ent);
        RefreshWeaponsUI(ent);
    }

    private static void ClearMission(ref Screen screen, int missionId)
    {
        if (screen.FireMissionId == missionId)
            screen.FireMissionId = null;

        if (screen.ViewingMissionId != missionId)
            return;

        screen.ViewingMissionId = null;
        screen.EditorWeapon = null;
        if (screen.State is FireMissionEdit or FireMissionView or FireMissionDelete)
            screen.State = FireMissionCreate;
    }

    private void OnSelectFireMission(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsSelectFireMissionMsg args)
    {
        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        var missionId = args.Id;
        if (!ent.Comp.FireMissions.Any(m => m.Id == missionId))
            return;

        screen.FireMissionId = args.Id;
        screen.Weapon = null;
        screen.State = Target;

        DirtyScreen(ent, args.First);
    }

    private void OnSelectStrikeVector(Entity<DropshipTerminalWeaponsComponent> ent, ref DropshipTerminalWeaponsSelectStrikeVectorMsg args)
    {
        if (!args.Direction.IsCardinal())
            return;

        ent.Comp.StrikeVector = args.Direction;
        ref var screen = ref args.First ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        screen.State = Target;

        DirtyField(ent.Owner, ent.Comp, nameof(DropshipTerminalWeaponsComponent.StrikeVector));
        DirtyScreen(ent, args.First);
    }

    private void OnRefreshNameModifier(Entity<ActiveFlareSignalComponent> ent, ref RefreshNameModifiersEvent args)
    {
        if (ent.Comp.Abbreviation == null)
            return;

        args.AddModifier(ent.Comp.Abbreviation);
    }

    private bool TrySelectTarget(Entity<DropshipTerminalWeaponsComponent> ent, EntityUid target)
    {
        if (!_dropship.TryGetGridDropship(ent, out var dropship) || _fireMission.HasActiveFireMission(dropship))
            return false;

        SetTerminalTargets(ent, GetNetEntity(target), target);
        return true;
    }

    public bool TrySetCameraTarget(EntityUid terminal, EntityUid? newTarget)
    {
        if (!TryComp(terminal, out DropshipTerminalWeaponsComponent? terminalComp) || terminalComp.CameraTarget == newTarget)
            return false;

        if (newTarget != null && !_dropship.TryGetGridDropship(terminal, out _))
            return false;

        SetTerminalTargets((terminal, terminalComp), terminalComp.Target, newTarget);
        return true;
    }

    private bool IsOffsetEditValid(Entity<DropshipTerminalWeaponsComponent> ent, FireMissionData mission, DropshipTerminalWeaponsEditFireMissionMsg args, out bool suspicious)
    {
        suspicious = false;
        if (!TryGetEntity(args.Weapon, out var weapon) ||
            !_dropship.TryGetGridDropship(ent, out var dropship) ||
            !_dropship.TryGetGridDropship(weapon.Value, out var weaponShip) || weaponShip.Owner != dropship.Owner ||
            !TryGetWeaponLocation(weapon.Value, out var location))
            return false;

        if (!IsShotAllowed(ent.Comp, location, args.Step, args.Offset))
        {
            suspicious = true;
            return false;
        }

        // An existing shot can still be cleared after unloading or changing ammunition.
        if (args.Offset == null)
            return true;

        if (!TryGetWeaponAmmo(weapon.Value, out var ammo))
            return false;

        if (ammo.Comp.FireMissionDelay is not { } delay)
        {
            var msg = Loc.GetString("rmc-dropship-firemission-invalid-ammo", ("ammo", ammo));
            _popup.PopupCursor(msg, args.Actor, PopupType.SmallCaution);
            return false;
        }

        return !mission.WeaponOffsets.Any(o => o.WeaponId == args.Weapon && o.Step != args.Step && Math.Abs(o.Step - args.Step) <= delay);
    }

    private static bool IsShotAllowed(DropshipTerminalWeaponsComponent terminal, DropshipWeaponPointLocation location, int step, int? offset)
    {
        return step >= terminal.MinTiming && step <= terminal.MaxTiming &&
               terminal.AllowedOffsets.TryGetValue(location, out var offsets) && offsets.Contains(offset);
    }

    public string? GetFireMissionStepError(DropshipTerminalWeaponsComponent terminal, DropshipWeaponPointLocation location,
        WeaponOffsetData shot, int? previousStep, int? delay)
    {
        if (!IsShotAllowed(terminal, location, shot.Step, shot.Offset))
            return Loc.GetString("rmc-dropship-firemission-check-offset", ("step", shot.Step));

        if (previousStep is { } previous && shot.Step - previous <= delay)
            return Loc.GetString("rmc-dropship-firemission-check-delay", ("step", shot.Step));

        return null;
    }

    protected virtual void RefreshWeaponsUI(Entity<DropshipTerminalWeaponsComponent> terminal)
    {
    }

    public bool TryGetWeaponAmmo(Entity<DropshipWeaponComponent?> weapon, out Entity<DropshipAmmoComponent> ammo)
    {
        ammo = default;
        if (!Resolve(weapon, ref weapon.Comp, false))
            return false;

        if (!_container.TryGetContainingContainer((weapon, null), out var container) ||
            !TryComp(container.Owner, out DropshipWeaponPointComponent? point) ||
            !_container.TryGetContainer(container.Owner, point.AmmoContainerSlotId, out var ammoContainer))
        {
            return false;
        }

        foreach (var contained in ammoContainer.ContainedEntities)
        {
            if (!TryComp(contained, out DropshipAmmoComponent? ammoComp))
                continue;

            ammo = (contained, ammoComp);
            return true;
        }

        return false;
    }

    public int GetWeaponRounds(Entity<DropshipWeaponComponent?> weapon)
    {
        if (TryGetWeaponAmmo(weapon, out var ammo))
            return ammo.Comp.Rounds;

        return 0;
    }

    private bool TryGetValidTarget(Entity<DropshipTerminalWeaponsComponent> terminal, out EntityUid target)
    {
        target = default;
        if (!TryGetEntity(terminal.Comp.Target, out var selected))
            return false;

        if (IsValidTarget(selected.Value, CasDebug))
        {
            target = selected.Value;
            return true;
        }

        if (!HasComp<DropshipLingeringTargetComponent>(selected))
            SetTerminalTargets(terminal, null, terminal.Comp.CameraTarget == selected ? null : terminal.Comp.CameraTarget);

        return false;
    }

    /// <summary>
    /// Checks if a target is valid for being fired upon
    /// </summary>
    private bool IsValidTarget(Entity<DropshipTargetComponent?> ent, bool allowOffPlanet = false)
    {
        if (!Resolve(ent, ref ent.Comp, false) || !ent.Comp.IsTargetableByWeapons)
            return false;

        return allowOffPlanet || HasComp<RMCPlanetComponent>(Transform(ent).GridUid);
    }

    public string GetUserAbbreviation(EntityUid user, int id)
    {
        var abbreviation = Loc.GetString("rmc-laser-designator-target-abbreviation", ("id", id));
        if (_squad.TryGetMemberSquad(user, out var squad))
        {
            var squadName = Name(squad);
            if (!string.IsNullOrWhiteSpace(squadName) && squadName.Length > 0)
                squadName = $"{squadName[0]}";

            abbreviation = Loc.GetString("rmc-laser-designator-target-abbreviation-squad", ("letter", squadName), ("id", id));
        }

        return abbreviation;
    }

    protected virtual void AddPvs(Entity<DropshipTerminalWeaponsComponent> terminal, Entity<ActorComponent?> actor)
    {
    }

    protected virtual void RemovePvs(Entity<DropshipTerminalWeaponsComponent> terminal, Entity<ActorComponent?> actor)
    {
    }

    private void AddPvsActors(Entity<DropshipTerminalWeaponsComponent> terminal)
    {
        foreach (var actor in _ui.GetActors(terminal.Owner, DropshipTerminalWeaponsUi.Key))
        {
            AddPvs(terminal, actor);
        }
    }

    private void RemovePvsActors(Entity<DropshipTerminalWeaponsComponent> terminal)
    {
        foreach (var actor in _ui.GetActors(terminal.Owner, DropshipTerminalWeaponsUi.Key))
        {
            RemovePvs(terminal, actor);
        }
    }

    private void StartTrackingActiveFlare(Entity<FlareSignalComponent> ent, EntityUid? user)
    {
        if (EnsureComp(ent, out ActiveFlareSignalComponent active))
            return;

        active.StartTrackingFrom = _timing.CurTime + ent.Comp.ActivationDelay;
        Dirty(ent, active);

        if (_net.IsClient)
            return;

        var id = ComputeNextId();
        active.Abbreviation = Loc.GetString("rmc-laser-designator-target-abbreviation", ("id", id));
        if (user != null)
            active.Abbreviation = GetUserAbbreviation(user.Value, id);
    }

    private bool IsFlareLit(EntityUid flare)
    {
        return TryComp(flare, out ExpendableLightComponent? expendable) && expendable.Activated;
    }

    private bool TryActivateSignalFlareTarget(Entity<ActiveFlareSignalComponent> ent)
    {
        if (HasComp<DropshipTargetComponent>(ent))
            return true;

        if (!IsFlareLit(ent))
            return false;

        if (ent.Comp.Abbreviation == null)
            return false;

        var target = new DropshipTargetComponent { Abbreviation = ent.Comp.Abbreviation };
        AddComp(ent, target, true);
        Dirty(ent, target);

        _name.RefreshNameModifiers(ent.Owner);
        _physics.SetBodyType(ent, BodyType.Static);

        return true;
    }

    public int ComputeNextId()
    {
        return _nextId++;
    }

    public void MakeDropshipTarget(EntityUid ent, string abbreviation)
    {
        var dropshipTarget = new DropshipTargetComponent { Abbreviation = abbreviation };
        AddComp(ent, dropshipTarget, true);
        Dirty(ent, dropshipTarget);
    }

    public override void Update(float frameTime)
    {
        var time = _timing.CurTime;
        var activeFlares = EntityQueryEnumerator<ActiveFlareSignalComponent, TransformComponent>();
        while (activeFlares.MoveNext(out var uid, out var active, out var xform))
        {
            if (active.StartTrackingFrom > _timing.CurTime)
                continue;

            active.LastCoordinates.Enqueue(GetNetCoordinates(xform.Coordinates));
            Dirty(uid, active);
            if (active.LastCoordinates.Count < 10)
                continue;

            active.LastCoordinates.Dequeue();
            var all = true;
            foreach (var last in active.LastCoordinates)
            {
                if (!TransformSystem.InRange(GetCoordinates(last), xform.Coordinates, 0.01f))
                {
                    all = false;
                    break;
                }
            }

            if (!all)
                continue;

            if (!TryActivateSignalFlareTarget((uid, active)))
                continue;

            RemCompDeferred<ActiveFlareSignalComponent>(uid);
        }

        var inFlight = EntityQueryEnumerator<AmmoInFlightComponent>();
        while (inFlight.MoveNext(out var uid, out var flight))
        {
            if (_net.IsClient)
                continue;

            if (!flight.WarnedSound)
            {
                flight.WarnedSound = true;
                Dirty(uid, flight);

                if (flight.SoundWarning != null)
                    _audio.PlayPvs(flight.SoundWarning, flight.Target);
            }

            if (time >= flight.WarningMarkerAt && !flight.WarnedMarker)
            {
                flight.WarnedMarker = true;
                Dirty(uid, flight);

                if (flight.MarkerWarning)
                {
                    flight.WarningMarker = SpawnAttachedTo(DropshipTargetMarker, flight.Target);
                    var despawn = EnsureComp<TimedDespawnComponent>(flight.WarningMarker.Value);
                    despawn.Lifetime = (float)(flight.MarkerAt - _timing.CurTime).TotalSeconds;
                }
            }

            if (flight.MarkerAt > time)
                continue;

            if (!flight.SpawnedMarker)
            {
                flight.SpawnedMarker = true;
                flight.Marker = SpawnAttachedTo(DropshipTargetMarker, flight.Target);
                Dirty(uid, flight);

                _audio.PlayPvs(flight.SoundMarker, flight.Marker.Value);

                if (_net.IsServer)
                    QueueDel(flight.WarningMarker);

                flight.WarningMarker = null;
            }

            if (flight.MarkerAt.Add(flight.MarkerDuration) > time)
                continue;

            if (flight.Marker != null)
            {
                if (_net.IsServer)
                    QueueDel(flight.Marker);

                flight.Marker = null;
                Dirty(uid, flight);
            }

            if (flight.NextShot > time)
                continue;

            if (flight.ShotsLeft > 0)
            {
                flight.ShotsLeft -= flight.ShotsPerVolley;
                flight.NextShot = time + flight.ShotDelay;
                flight.SoundShotsLeft--;
                Dirty(uid, flight);

                var spread = Vector2.Zero;
                if (flight.BulletSpread is > 0)
                    spread = _random.NextVector2((float)-flight.BulletSpread, (float)flight.BulletSpread);

                var landing = flight.Target.Offset(spread);

                var targetMap = TransformSystem.ToMapCoordinates(landing.SnapToGrid(EntityManager));

                foreach (var effect in flight.ImpactEffects)
                {
                    Spawn(effect, targetMap, rotation: _random.NextAngle());
                }

                if (flight.Damage != null)
                {
                    _damageables.Clear();
                    _entityLookup.GetEntitiesInRange(targetMap, 0.49f, _damageables, LookupFlags.Uncontained);

                    foreach (var damageable in _damageables)
                    {
                        _damageable.TryChangeDamage(
                            damageable,
                            flight.Damage,
                            damageable: damageable,
                            armorPiercing: flight.ArmorPiercing
                        );
                    }
                }

                if (flight.Implosion != null)
                {
                    _rmcImplosion.Implode(flight.Implosion, targetMap);
                }

                if (flight.Fire != null)
                {
                    var chain = _onCollide.SpawnChain();
                    if (flight.Fire.Total is { } total)
                    {
                        var tiles = new List<Vector2i>();
                        for (var x = -flight.Fire.Range; x <= flight.Fire.Range; x++)
                        {
                            for (var y = -flight.Fire.Range; y <= flight.Fire.Range; y++)
                            {
                                tiles.Add((x, y));
                            }
                        }

                        for (var i = 0; i < total; i++)
                        {
                            if (tiles.Count == 0)
                                break;

                            var tile = _random.PickAndTake(tiles);
                            var coords = flight.Target.Offset(tile);
                            _rmcFlammable.SpawnFire(coords,
                                flight.Fire.Type,
                                chain,
                                flight.Fire.Range,
                                flight.Fire.Intensity,
                                flight.Fire.Duration,
                                out _
                            );
                        }
                    }
                    else
                    {
                        _rmcFlammable.SpawnFireLines(flight.Fire.Type,
                            flight.Target,
                            flight.Fire.CardinalRange,
                            flight.Fire.OrdinalRange,
                            flight.Fire.Intensity,
                            flight.Fire.Duration);

                        for (var x = -flight.Fire.Range; x <= flight.Fire.Range; x++)
                        {
                            for (var y = -flight.Fire.Range; y <= flight.Fire.Range; y++)
                            {
                                var coords = flight.Target.Offset(new Vector2(x, y));
                                _rmcFlammable.SpawnFire(coords,
                                    flight.Fire.Type,
                                    chain,
                                    flight.Fire.Range,
                                    flight.Fire.Intensity,
                                    flight.Fire.Duration,
                                    out _
                                );
                            }
                        }
                    }
                }

                if (flight.Explosion != null)
                {
                    TryDeleteDestructibleWallAt(landing);
                    _rmcExplosion.QueueExplosion(targetMap,
                        flight.Explosion.Type,
                        flight.Explosion.Total,
                        flight.Explosion.Slope,
                        flight.Explosion.Max,
                        uid,
                        canCreateVacuum: false
                    );
                }

                if (flight.SoundShotsLeft <= 0)
                {
                    flight.SoundShotsLeft = flight.SoundEveryShots;
                    _audio.PlayPvs(flight.SoundImpact, flight.Target);
                }

                continue;
            }

            flight.PlayGroundSoundAt ??= _timing.CurTime + flight.SoundTravelTime;
            Dirty(uid, flight);

            if (time >= flight.PlayGroundSoundAt)
            {
                _audio.PlayPvs(flight.SoundGround, flight.Target);
                if (_net.IsServer)
                    QueueDel(uid);
            }
        }

        var query = EntityQueryEnumerator<ActiveLaserDesignatorComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var active, out var xform))
        {
            if (!TransformSystem.InRange(xform.Coordinates, active.Origin, active.BreakRange))
                RemCompDeferred<ActiveLaserDesignatorComponent>(uid);
        }
    }

    private bool IsWall(EntityUid uid)
    {
        return _tagSystem.HasTag(uid, "Wall");
    }

    private bool HasNonDeletableWallOnTile(EntityCoordinates impactCoords)
    {
        if (TransformSystem.GetGrid(impactCoords) is not { } gridUid ||
            !TryComp(gridUid, out MapGridComponent? grid))
            return false;

        var tile = _map.LocalToTile(gridUid, grid, impactCoords);
        var anchored = _map.GetAnchoredEntities(gridUid, grid, tile);

        var foundWall = false;
        while (anchored.MoveNext(out var uid))
        {
            if (!IsWall(uid.Value))
                continue;

            foundWall = true;
            if (_wallDeletableQuery.HasComp(uid.Value))
                return false;
        }
        return foundWall;
    }

    private EntityCoordinates FindAlternateLandingTile(EntityCoordinates desired, EntityCoordinates original, int maxRadius = 3)
    {
        var origin = desired.SnapToGrid(EntityManager);
        var maximumX = original.Position.X + maxRadius;
        var maximumY = original.Position.Y + maxRadius;
        var minimumX = original.Position.X - maxRadius;
        var minimumY = original.Position.Y - maxRadius;

        for (var r = 1; r <= maxRadius; r++)
        {
            for (var x = -r; x <= r; x++)
            for (var y = -r; y <= r; y++)
            {
                if (Math.Abs(x) != r && Math.Abs(y) != r)
                    continue;

                var candidate = origin.Offset(new Vector2i(x, y));
                if (!(!(candidate.Position.X <= minimumX) && (candidate.Position.X <= maximumX) && !(candidate.Position.Y <= minimumY) && (candidate.Position.Y <= maximumY)))
                    continue;

                if (!HasNonDeletableWallOnTile(candidate))
                    return candidate;
            }
        }

        for (var r = 1; r <= maxRadius; r++)
        {
            for (var x = -r; x <= r; x++)
            for (var y = -r; y <= r; y++)
            {
                if (Math.Abs(x) != r && Math.Abs(y) != r)
                    continue;

                var candidate = original.Offset(new Vector2i(x, y));
                if (!HasNonDeletableWallOnTile(candidate))
                    return candidate;
            }
        }

        return origin;
    }

    private bool TryDeleteDestructibleWallAt(EntityCoordinates impactCoords)
    {
        if (TransformSystem.GetGrid(impactCoords) is not { } gridUid ||
            !TryComp(gridUid, out MapGridComponent? grid))
            return false;

        var tile = _map.LocalToTile(gridUid, grid, impactCoords);
        var anchored = _map.GetAnchoredEntities(gridUid, grid, tile);

        while (anchored.MoveNext(out var uid))
        {
            if (!_wallDeletableQuery.HasComp(uid.Value))
                continue;

            QueueDel(uid.Value);
            return true;
        }

        return false;
    }

    public void TargetUpdated(Entity<DropshipTargetComponent> ent)
    {
        var terminals = EntityQueryEnumerator<DropshipTerminalWeaponsComponent>();
        while (terminals.MoveNext(out var uid, out var terminal))
        {
            var span = CollectionsMarshal.AsSpan(terminal.Medevacs);
            for (var i = 0; i < span.Length; i++)
            {
                ref var target = ref span[i];
                if (target.Id != GetNetEntity(ent.Owner))
                    continue;

                target = target with { Name = ent.Comp.Abbreviation };
                break;
            }

            Dirty(uid, terminal);
        }
    }

    private EntityUid? EnsureTargetEye(Entity<DropshipTerminalWeaponsComponent> terminal, Entity<DropshipTargetComponent?>? targetNullable)
    {
        if (targetNullable == null)
            return null;

        var target = targetNullable.Value;
        if (!Resolve(target, ref target.Comp, false))
            return HasComp<EyeComponent>(target) ? target.Owner : null;

        if (!target.Comp.Eyes.TryGetValue(terminal, out var eye))
        {
            if (_net.IsClient)
                return null;

            eye = SpawnAttachedTo(null, target.Owner.ToCoordinates());
            target.Comp.Eyes[terminal] = eye;
            Dirty(target);

            var eyeComp = EnsureComp<EyeComponent>(eye);
            _eye.SetDrawFov(eye, false, eyeComp);

            var targetEyeComp = EnsureComp<DropshipTargetEyeComponent>(eye);
            targetEyeComp.Target = target;
            Dirty(eye, targetEyeComp);
        }

        return eye;
    }

    public bool TryGetTargetEye(
        Entity<DropshipTerminalWeaponsComponent> terminal,
        Entity<DropshipTargetComponent?> target,
        out EntityUid eye)
    {
        if (Resolve(target, ref target.Comp, false))
            return target.Comp.Eyes.TryGetValue(terminal, out eye);

        // A fire mission supplies its own moving eye.
        if (HasComp<EyeComponent>(target))
        {
            eye = target;
            return true;
        }

        eye = default;
        return false;
    }

    public void MakeTarget(EntityUid target, string abbreviation, bool targetableByWeapons)
    {
        var targetComp = new DropshipTargetComponent()
        {
            Abbreviation = abbreviation,
            IsTargetableByWeapons = targetableByWeapons,
        };

        AddComp(target, targetComp, true);
    }

    private void SetScreenUtility<T>(Entity<DropshipTerminalWeaponsComponent> ent, bool first, DropshipTerminalWeaponsScreen state, NetEntity? selected = null) where T : IComponent
    {
        if (!_dropship.TryGetGridDropship(ent, out var dropship) ||
            dropship.Comp.AttachmentPoints.Count == 0)
        {
            return;
        }

        var hasUtility = false;
        var hasElectronicSystem = false;
        var hasWeaponSystem = false;
        foreach (var point in dropship.Comp.AttachmentPoints)
        {
            if (TryComp(point, out DropshipElectronicSystemPointComponent? electronicSystemComp) &&
                _container.TryGetContainer(point, electronicSystemComp.ContainerId, out var electronicSystemContainer) &&
                electronicSystemContainer.ContainedEntities.Count > 0)
            {
                foreach (var contained in electronicSystemContainer.ContainedEntities)
                {
                    if (!HasComp<T>(contained))
                        continue;

                    hasElectronicSystem = true;
                    break;
                }
            }

            if (TryComp(point, out DropshipWeaponPointComponent? weaponPointComponent) &&
                _container.TryGetContainer(point, weaponPointComponent.WeaponContainerSlotId, out var weaponContainer) &&
                weaponContainer.ContainedEntities.Count > 0)
            {
                foreach (var contained in weaponContainer.ContainedEntities)
                {
                    if (!HasComp<T>(contained))
                        continue;

                    hasWeaponSystem = true;
                    break;
                }
            }

            if (!TryComp(point, out DropshipUtilityPointComponent? utilityComp) ||
                !_container.TryGetContainer(point, utilityComp.UtilitySlotId, out var container) ||
                container.ContainedEntities.Count == 0)
            {
                continue;
            }

            foreach (var contained in container.ContainedEntities)
            {
                if (!HasComp<T>(contained))
                    continue;

                hasUtility = true;
                break;
            }
        }

        if (!hasUtility && !hasElectronicSystem && !hasWeaponSystem)
            return;

        ref var screen = ref first ? ref ent.Comp.ScreenOne : ref ent.Comp.ScreenTwo;
        screen.State = state;
        screen.System = selected;

        Dirty(ent);
        RefreshWeaponsUI(ent);
    }

    /// <summary>
    ///     Tries to get the <see cref="DropshipWeaponPointLocation"/> of the weapon point the weapon is installed in.
    /// </summary>
    /// <param name="weaponEntity">The entity to check the location of</param>
    /// <param name="locationId">The location of the weapon point</param>
    /// <returns>True if a location was found</returns>
    public bool TryGetWeaponLocation(EntityUid weaponEntity, out DropshipWeaponPointLocation locationId)
    {
        locationId = default;

        if (!_container.TryGetContainingContainer(weaponEntity, out var container))
            return false;

        if (!TryComp(container.Owner, out DropshipWeaponPointComponent? point))
            return false;

        if (point.Location is not { } location)
            return false;

        locationId = location;
        return true;
    }

    /// <summary>
    ///     Collects and validates shots for weapons still mounted on the dropship.
    ///     A mission can start with no shots only if it was programmed that way.
    /// </summary>
    /// <param name="dropship">The dropship entity performing the fire mission</param>
    /// <param name="terminal">The terminal used to start the mission</param>
    /// <param name="mission">The data related to the selected fire mission</param>
    /// <param name="user">The entity that tried to start the fire mission</param>
    /// <param name="shots">On success, the shots for each mounted weapon in step order</param>
    /// <returns>True if the shots are valid or an intentionally empty fire mission is allowed</returns>
    private bool TryGetFireMissionShots(Entity<DropshipComponent> dropship, DropshipTerminalWeaponsComponent terminal, FireMissionData mission, EntityUid user,
        out List<WeaponOffsetData> shots)
    {
        shots = new List<WeaponOffsetData>(mission.WeaponOffsets.Count);
        if (mission.WeaponOffsets.Count == 0)
            return true;

        foreach (var point in dropship.Comp.AttachmentPoints)
        {
            if (!TryComp(point, out DropshipWeaponPointComponent? mount) || mount.Location is not { } location ||
                !_dropship.TryGetAttachmentContained(point, mount.WeaponContainerSlotId, out var weapon) ||
                !TryComp(weapon, out DropshipWeaponComponent? weaponComp))
                continue;

            var weaponId = GetNetEntity(weapon);
            var firstShot = shots.Count;
            foreach (var shot in mission.WeaponOffsets)
            {
                if (shot.WeaponId == weaponId)
                    shots.Add(shot);
            }

            var count = shots.Count - firstShot;
            if (count == 0)
                continue;

            if (!TryGetFiringAmmo((weapon, weaponComp), DropshipWeaponStrikeType.FireMission, user, out var ammo, count))
                return false;

            for (var i = firstShot; i < shots.Count; i++)
            {
                int? previous = i > firstShot ? shots[i - 1].Step : null;
                if (GetFireMissionStepError(terminal, location, shots[i], previous, ammo.Comp.FireMissionDelay) is not { } error)
                    continue;

                _popup.PopupCursor(error, user, PopupType.SmallCaution);
                return false;
            }
        }

        if (shots.Count > 0)
            return true;

        _popup.PopupCursor(Loc.GetString("rmc-dropship-firemission-missing-mounts"), user, PopupType.SmallCaution);
        return false;
    }

    /// <summary>
    ///     Attempt to start a fire mission at the target's location using the terminal's camera offset and strike vector.
    ///     The active mission keeps its own copy of the shots so later edits do not affect it.
    /// </summary>
    /// <param name="terminal">The terminal used to start the mission</param>
    /// <param name="dropship">The dropship entity performing the fire mission</param>
    /// <param name="target">The target of the fire mission</param>
    /// <param name="user">The entity that tried to start the fire mission</param>
    /// <param name="missionData">The fire mission data, this determines when and where to shoot</param>
    /// <returns>True if a fire mission was successfully started</returns>
    private bool TryStartFireMission(Entity<DropshipTerminalWeaponsComponent> terminal, Entity<DropshipComponent> dropship, EntityUid target, EntityUid user, FireMissionData missionData)
    {
        if (!FireMissionData.IsValidLength(missionData.LengthTiles, terminal.Comp.MaxTiming))
            return false;

        if (HasComp<ActiveFireMissionComponent>(dropship))
        {
            var cooldownMsg = Loc.GetString("rmc-dropship-firemission-cooldown");
            _popup.PopupCursor(cooldownMsg, user, PopupType.SmallCaution);
            return false;
        }

        if (!CanFireFromDropship(dropship, user, fireInTransport: false, minTravelTime: terminal.Comp.MinFireMissionTravelTime))
            return false;

        if (!TryGetFireMissionShots(dropship, terminal.Comp, missionData, user, out var shots))
            return false;

        var coordinates = TransformSystem.GetMapCoordinates(target);
        var offset = terminal.Comp.Offset;
        var targetEntity = Spawn(null, coordinates);
        var missionEye = SpawnAttachedTo(null, targetEntity.ToCoordinates(offset));
        var eyeComp = EnsureComp<EyeComponent>(missionEye);
        _eye.SetDrawFov(missionEye, false, eyeComp);

        var activeFireMission = EnsureComp<ActiveFireMissionComponent>(dropship);
        activeFireMission.StartTime = _timing.CurTime;
        activeFireMission.TargetCoordinates = targetEntity.ToCoordinates();
        activeFireMission.MaxSteps = terminal.Comp.MaxTiming;
        activeFireMission.StrikeVector = terminal.Comp.StrikeVector;
        activeFireMission.Offset = offset;
        activeFireMission.MissionEye = missionEye;
        activeFireMission.WatchingTerminal = terminal.Owner;
        activeFireMission.MissionName = missionData.Name;
        activeFireMission.LaunchTarget = Comp<DropshipTargetComponent>(target).Abbreviation;
        activeFireMission.LengthTiles = missionData.LengthTiles;
        activeFireMission.Shots = shots;
        Dirty(dropship, activeFireMission);

        _adminLog.Add(LogType.RMCDropshipWeapon,
            $"{ToPrettyString(user):player} launched fire mission '{missionData.Name}' from {ToPrettyString(dropship):dropship} targeting {ToPrettyString(target):target} " +
            $"at {coordinates} with offset {offset}, heading {activeFireMission.StrikeVector}, length {missionData.LengthTiles} m and {shots.Count} scheduled shots");

        var msg = shots.Count < missionData.WeaponOffsets.Count
            ? Loc.GetString("rmc-dropship-firemission-started-partial", ("mounted", shots.Count), ("total", missionData.WeaponOffsets.Count))
            : Loc.GetString("rmc-dropship-firemission-started");
        _popup.PopupCursor(msg, user, PopupType.SmallCaution);

        return true;
    }

    /// <summary>
    ///     Try to fire the dropship weapon at the targeted location.
    /// </summary>
    /// <param name="weapon">The weapon being shot</param>
    /// <param name="targetCoordinates">The target coordinates</param>
    /// <param name="strikeType">The <see cref="DropshipWeaponStrikeType"/></param>
    /// <param name="actor">The entity trying to shoot the weapon</param>
    /// <param name="terminalComp">The terminal used to shoot the weapon</param>
    /// <param name="weaponComp">The <see cref="DropshipWeaponComponent"/> of the shooting weapon</param>
    /// <returns>True if the weapon was fired</returns>
    public bool TryFireWeapon(EntityUid weapon, EntityCoordinates targetCoordinates, DropshipWeaponStrikeType strikeType, EntityUid? actor = null, DropshipTerminalWeaponsComponent? terminalComp = null, DropshipWeaponComponent? weaponComp = null)
    {
        if (!_dropship.TryGetGridDropship(weapon, out var dropship))
            return false;

        if (!Resolve(weapon, ref weaponComp, false))
            return false;

        var targetTile = targetCoordinates.SnapToGrid(EntityManager);
        if (!CasDebug && !_area.CanCAS(targetTile))
        {
            if (actor is { } user)
                _popup.PopupCursor(Loc.GetString("rmc-laser-designator-not-cas"), user);

            return false;
        }

        if (!CanFireFromDropship(dropship, actor, weaponComp.FireInTransport))
            return false;

        if (strikeType == DropshipWeaponStrikeType.Direct && _fireMission.HasActiveFireMission(dropship))
            return false;

        if (!TryGetFiringAmmo((weapon, weaponComp), strikeType, actor, out var ammo))
            return false;

        var aim = strikeType == DropshipWeaponStrikeType.Direct ? targetTile : targetCoordinates;
        FireWeapon((weapon, weaponComp), ammo, aim, strikeType, dropship, actor, terminalComp);
        return true;
    }

    /// <summary>
    ///     Checks if the dropship is in flight and, when required, performing a flyby.
    /// </summary>
    /// <param name="dropship">The dropship to check</param>
    /// <param name="actor">The entity trying to fire the weapon, if any</param>
    /// <param name="fireInTransport">Whether the weapon can fire outside of a flyby</param>
    /// <param name="minTravelTime">The minimum travel time that must remain before arrival, if required</param>
    /// <returns>True if the flight restrictions allow firing</returns>
    private bool CanFireFromDropship(EntityUid dropship, EntityUid? actor, bool fireInTransport, TimeSpan? minTravelTime = null)
    {
        if (GetFlightRestriction(dropship, fireInTransport, out var details, minTravelTime) is not { } reason)
            return true;

        if (actor is { } user)
            _popup.PopupCursor(details ?? reason, user, PopupType.SmallCaution);

        return false;
    }

    public string? GetFlightRestriction(EntityUid dropship, bool fireInTransport, out string? details, TimeSpan? minTravelTime = null)
    {
        details = null;
        if (CasDebug)
            return null;

        if (!TryComp(dropship, out FTLComponent? ftl) || ftl.State is not (FTLState.Travelling or FTLState.Arriving))
            return Loc.GetString("rmc-dropship-weapons-fire-not-flying");

        // TODO RMC14 fire mission only weapons
        if (!fireInTransport && !HasComp<DropshipInFlyByComponent>(dropship))
            return Loc.GetString("rmc-dropship-weapons-flyby-only");

        if (minTravelTime is { } minimum && (ftl.State != FTLState.Travelling || ftl.StateTime.End - _timing.CurTime < minimum))
        {
            details = Loc.GetString("rmc-dropship-firemission-too-late", ("seconds", minimum.TotalSeconds));
            return Loc.GetString("rmc-dropship-firemission-insufficient-time");
        }

        return null;
    }

    /// <summary>
    ///     Returns the loaded ammunition if it supports the strike and has enough rounds for
    ///     all requested shots. Each shot consumes ammo when it fires.
    /// </summary>
    /// <param name="weapon">The weapon to check.</param>
    /// <param name="strikeType">The method used to fire the weapon</param>
    /// <param name="actor">The entity trying to fire the weapon, if any</param>
    /// <param name="ammo">On success, the ammunition loaded in the weapon</param>
    /// <param name="requiredShots">The amount of times the weapon should be able to shoot</param>
    /// <returns>True if the weapon has enough compatible ammunition for all requested shots</returns>
    private bool TryGetFiringAmmo(Entity<DropshipWeaponComponent> weapon, DropshipWeaponStrikeType strikeType,
        EntityUid? actor, out Entity<DropshipAmmoComponent> ammo, int requiredShots = 1)
    {
        ammo = default;

        if (!TryGetWeaponAmmo(weapon.AsNullable(), out ammo) || ammo.Comp.Rounds < ammo.Comp.RoundsPerShot * requiredShots)
        {
            if (actor is { } user)
                _popup.PopupCursor(Loc.GetString("rmc-dropship-weapons-fire-no-ammo", ("weapon", weapon.Owner)), user);

            return false;
        }

        if (strikeType == DropshipWeaponStrikeType.FireMission && ammo.Comp.FireMissionDelay == null)
        {
            if (actor is { } user)
                _popup.PopupCursor(Loc.GetString("rmc-dropship-firemission-invalid-ammo", ("ammo", ammo)), user, PopupType.SmallCaution);

            return false;
        }

        return true;
    }

    private static TimeSpan ClampTravelTime(TimeSpan travelTime)
    {
        return travelTime < MinTravelTime ? MinTravelTime : travelTime;
    }

    private void FireWeapon(Entity<DropshipWeaponComponent> weapon, Entity<DropshipAmmoComponent> ammo, EntityCoordinates targetCoordinates,
        DropshipWeaponStrikeType strikeType, EntityUid dropship, EntityUid? actor, DropshipTerminalWeaponsComponent? terminalComp)
    {
        var time = _timing.CurTime;
        var isFireMission = strikeType == DropshipWeaponStrikeType.FireMission;
        var targetSpread = isFireMission ? ammo.Comp.TargetSpread / 2 : ammo.Comp.TargetSpread;
        var groundSound = isFireMission ? ammo.Comp.SoundCockpit : ammo.Comp.SoundGround;
        var soundTravelTime = isFireMission ? TimeSpan.Zero : ammo.Comp.SoundTravelTime;

        var ev = new DropshipWeaponShotEvent(
            targetSpread,
            ammo.Comp.BulletSpread,
            ammo.Comp.TravelTime,
            ammo.Comp.RoundsPerShot,
            ammo.Comp.ShotsPerVolley,
            ammo.Comp.Damage,
            ammo.Comp.ArmorPiercing,
            soundTravelTime,
            ammo.Comp.SoundCockpit,
            ammo.Comp.SoundMarker,
            groundSound,
            ammo.Comp.SoundImpact,
            ammo.Comp.SoundWarning,
            ammo.Comp.MarkerWarning,
            ammo.Comp.ImpactEffects,
            ammo.Comp.Explosion,
            ammo.Comp.Implosion,
            ammo.Comp.Fire,
            ammo.Comp.SoundEveryShots
        );
        RaiseLocalEvent(dropship, ref ev);

        var travelTime = isFireMission ? TimeSpan.Zero : ClampTravelTime(ev.TravelTime);
        var markerDuration = isFireMission ? TimeSpan.Zero : DefaultMarkerDuration;

        ammo.Comp.Rounds -= ammo.Comp.RoundsPerShot;
        _appearance.SetData(ammo, DropshipAmmoVisuals.Fill, ammo.Comp.Rounds);
        _powerloader.SyncAppearance(Transform(weapon).ParentUid);
        Dirty(ammo);

        _audio.PlayPvs(ev.SoundCockpit, weapon);
        weapon.Comp.NextFireAt = time + weapon.Comp.FireDelay;
        Dirty(weapon);

        var spread = ev.Spread;
        var targetCoords = targetCoordinates;
        if (spread != 0)
            targetCoords = targetCoords.Offset(_random.NextVector2(-spread, spread));

        if (ev.Explosion != null && HasNonDeletableWallOnTile(targetCoords))
            targetCoords = FindAlternateLandingTile(targetCoords, targetCoordinates, (int)spread);

        var inFlight = Spawn(null, MapCoordinates.Nullspace);
        var inFlightComp = new AmmoInFlightComponent
        {
            Target = targetCoords,
            MarkerAt = time + travelTime,
            ShotsLeft = ev.RoundsPerShot,
            ShotsPerVolley = ev.ShotsPerVolley,
            Damage = ev.Damage,
            ArmorPiercing = ev.ArmorPiercing,
            BulletSpread = ev.BulletSpread,
            SoundTravelTime = ev.SoundTravelTime,
            SoundMarker = ev.SoundMarker,
            SoundGround = ev.SoundGround,
            SoundImpact = ev.SoundImpact,
            SoundWarning = ev.SoundWarning,
            MarkerWarning = ev.MarkerWarning,
            WarningMarkerAt = time + markerDuration,
            ImpactEffects = ev.ImpactEffect,
            Explosion = ev.Explosion,
            Implosion = ev.Implosion,
            Fire = ev.Fire,
            SoundEveryShots = ev.SoundEveryShots,
            MarkerDuration = markerDuration,

            WarnedSound = isFireMission,
            WarnedMarker = isFireMission,
            SpawnedMarker = isFireMission,
        };
        AddComp(inFlight, inFlightComp, true);

        if (ammo.Comp.DeleteOnEmpty && ammo.Comp.Rounds <= 0)
            QueueDel(ammo);

        if (terminalComp == null)
            return;

        _adminLog.Add(LogType.RMCDropshipWeapon,
            $"{ToPrettyString(actor)} fired {ToPrettyString(weapon)} at {ToPrettyString(terminalComp.Target)}");
    }
}

/// <summary>
///     Raised on a dropship when it shoots any of its weapons.
/// </summary>
[ByRefEvent]
public record struct DropshipWeaponShotEvent(
    float Spread,
    int? BulletSpread,
    TimeSpan TravelTime,
    int RoundsPerShot,
    int ShotsPerVolley,
    DamageSpecifier? Damage,
    int ArmorPiercing,
    TimeSpan SoundTravelTime,
    SoundSpecifier? SoundCockpit,
    SoundSpecifier? SoundMarker,
    SoundSpecifier? SoundGround,
    SoundSpecifier? SoundImpact,
    SoundSpecifier? SoundWarning,
    bool MarkerWarning,
    List<EntProtoId> ImpactEffect,
    RMCExplosion? Explosion,
    RMCImplosion? Implosion,
    RMCFire? Fire,
    int SoundEveryShots
);

[Serializable, NetSerializable]
public enum SignalFlareVisuals : byte
{
    BeaconState
}
