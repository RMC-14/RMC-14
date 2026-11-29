using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Sprite;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Tools;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Audio;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Popups;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Content.Shared.Toggleable;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Content.Shared.UserInterface;
using Content.Shared.Weapons.Melee;
using Content.Shared.Wires;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;
using System.Linq;
using System.Numerics;
using static Content.Shared.Popups.PopupType;

namespace Content.Shared._RMC14.Power;

public abstract partial class SharedRMCPowerSystem : EntitySystem
{
    private static readonly EntProtoId ApcScrap = "CMSheetMetal1";
    private static readonly ProtoId<ToolQualityPrototype> PulsingTool = "Pulsing";
    private static readonly ProtoId<TagPrototype> WallTag = "Wall";

    [Dependency] protected readonly SharedPointLightSystem Pointlight = default!;
    [Dependency] private readonly AccessReaderSystem _accessReader = default!;
    [Dependency] private readonly SharedAppearanceSystem _appearance = default!;
    [Dependency] private readonly AreaSystem _area = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly MetaDataSystem _metaData = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedPowerReceiverSystem _powerReceiver = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SkillsSystem _skills = default!;
    [Dependency] private readonly SharedRMCSpriteSystem _sprite = default!;
    [Dependency] private readonly SharedStackSystem _stack = default!;
    [Dependency] private readonly TagSystem _tags = default!;
    [Dependency] private readonly SharedToolSystem _tool = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedWiresSystem _wires = default!;

    protected readonly HashSet<EntityUid> ToUpdate = new();
    private readonly Dictionary<MapId, HashSet<EntityUid>> _reactorPoweredLights = new();
    private readonly Dictionary<MapId, HashSet<EntityUid>> _reactorsByMap = new();
    private readonly HashSet<MapId> _reactorsUpdated = new();
    private readonly HashSet<EntityUid> _wallLookup = new();
    private bool _recalculate;

    private EntityQuery<RMCApcComponent> _apcQuery;
    private EntityQuery<AppearanceComponent> _appearanceQuery;
    private EntityQuery<RMCAreaPowerComponent> _areaPowerQuery;
    private EntityQuery<AreaComponent> _areaQuery;
    private EntityQuery<RMCPowerReceiverComponent> _powerReceiverQuery;
    private EntityQuery<RMCPowerSourceComponent> _powerSourceQuery;
    private EntityQuery<RMCPowerStorageComponent> _powerStorageQuery;
    private EntityQuery<RMCSmesComponent> _smesQuery;

    public override void Initialize()
    {
        _apcQuery = GetEntityQuery<RMCApcComponent>();
        _appearanceQuery = GetEntityQuery<AppearanceComponent>();
        _areaPowerQuery = GetEntityQuery<RMCAreaPowerComponent>();
        _areaQuery = GetEntityQuery<AreaComponent>();
        _powerReceiverQuery = GetEntityQuery<RMCPowerReceiverComponent>();
        _powerSourceQuery = GetEntityQuery<RMCPowerSourceComponent>();
        _powerStorageQuery = GetEntityQuery<RMCPowerStorageComponent>();
        _smesQuery = GetEntityQuery<RMCSmesComponent>();

        SubscribeLocalEvent<RMCApcComponent, ComponentStartup>(OnApcStartup);
        SubscribeLocalEvent<RMCApcComponent, MapInitEvent>(OnApcMapInit);
        SubscribeLocalEvent<RMCApcComponent, EntParentChangedMessage>(OnApcUpdate);
        SubscribeLocalEvent<RMCApcComponent, AnchorStateChangedEvent>(OnApcUpdate);
        SubscribeLocalEvent<RMCApcComponent, ComponentRemove>(OnApcRemove);
        SubscribeLocalEvent<RMCApcComponent, EntityTerminatingEvent>(OnApcRemove);
        SubscribeLocalEvent<RMCApcComponent, BreakageEventArgs>(OnApcBreakage);
        SubscribeLocalEvent<RMCApcComponent, BeforeDamageChangedEvent>(OnApcBeforeDamageChanged,
            after: [typeof(SharedGodmodeSystem)]);
        SubscribeLocalEvent<RMCApcComponent, InteractUsingEvent>(OnApcInteractUsing);
        SubscribeLocalEvent<RMCApcComponent, InteractHandEvent>(OnApcInteractHand);
        SubscribeLocalEvent<RMCApcComponent, ActivatableUIOpenAttemptEvent>(OnApcActivatableUIOpenAttempt);
        SubscribeLocalEvent<RMCApcComponent, ExaminedEvent>(OnApcExamined);
        SubscribeLocalEvent<RMCApcComponent, AttemptChangePanelEvent>(OnApcAttemptChangePanel);
        SubscribeLocalEvent<RMCApcComponent, PanelChangedEvent>(OnApcPanelChanged);
        SubscribeLocalEvent<RMCApcComponent, RMCApcInstallTerminalDoAfterEvent>(OnApcInstallTerminalDoAfter);
        SubscribeLocalEvent<RMCApcComponent, RMCApcRemoveTerminalDoAfterEvent>(OnApcRemoveTerminalDoAfter);
        SubscribeLocalEvent<RMCApcComponent, RMCApcInstallElectronicsDoAfterEvent>(OnApcInstallElectronicsDoAfter);
        SubscribeLocalEvent<RMCApcComponent, RMCApcRemoveElectronicsDoAfterEvent>(OnApcRemoveElectronicsDoAfter);
        SubscribeLocalEvent<RMCApcComponent, RMCApcSecureElectronicsDoAfterEvent>(OnApcSecureElectronicsDoAfter);
        SubscribeLocalEvent<RMCApcComponent, RMCApcUnsecureElectronicsDoAfterEvent>(OnApcUnsecureElectronicsDoAfter);
        SubscribeLocalEvent<RMCApcComponent, RMCApcRepairFrameDoAfterEvent>(OnApcRepairFrameDoAfter);
        SubscribeLocalEvent<RMCApcComponent, RMCApcDeconstructDoAfterEvent>(OnApcDeconstructDoAfter);

        SubscribeLocalEvent<RMCApcFrameComponent, InteractUsingEvent>(OnApcFrameInteractUsing);
        SubscribeLocalEvent<RMCApcFrameComponent, AfterInteractEvent>(OnApcFrameAfterInteract);

        SubscribeLocalEvent<RMCApcConstructionFrameComponent, ComponentStartup>(OnApcConstructionFrameStartup);
        SubscribeLocalEvent<RMCApcConstructionFrameComponent, MapInitEvent>(OnApcConstructionFrameUpdate);
        SubscribeLocalEvent<RMCApcConstructionFrameComponent, EntParentChangedMessage>(OnApcConstructionFrameUpdate);

        SubscribeLocalEvent<RMCPowerReceiverComponent, MapInitEvent>(OnReceiverMapInit);
        SubscribeLocalEvent<RMCPowerReceiverComponent, EntParentChangedMessage>(OnReceiverUpdate);
        SubscribeLocalEvent<RMCPowerReceiverComponent, AnchorStateChangedEvent>(OnReceiverUpdate);
        SubscribeLocalEvent<RMCPowerReceiverComponent, ComponentRemove>(OnReceiverRemove);
        SubscribeLocalEvent<RMCPowerReceiverComponent, EntityTerminatingEvent>(OnReceiverRemove);
        SubscribeLocalEvent<RMCPowerReceiverComponent, DoorStateChangedEvent>(OnReceiverDoorStateChanged);
        SubscribeLocalEvent<RMCPowerReceiverComponent, ItemToggledEvent>(OnReceiverItemToggled);

        SubscribeLocalEvent<RMCFusionReactorComponent, MapInitEvent>(OnFusionReactorMapInit);
        SubscribeLocalEvent<RMCFusionReactorComponent, EntityUnpausedEvent>(OnFusionReactorUnpaused);
        SubscribeLocalEvent<RMCFusionReactorComponent, EntParentChangedMessage>(OnFusionReactorMoved);
        SubscribeLocalEvent<RMCFusionReactorComponent, ComponentRemove>(OnFusionReactorRemoved);
        SubscribeLocalEvent<RMCFusionReactorComponent, EntityTerminatingEvent>(OnFusionReactorRemoved);
        SubscribeLocalEvent<RMCFusionReactorComponent, InteractUsingEvent>(OnFusionReactorInteractUsing);
        SubscribeLocalEvent<RMCFusionReactorComponent, RMCFusionReactorCellDoAfterEvent>(OnFusionReactorCellDoAfter);
        SubscribeLocalEvent<RMCFusionReactorComponent, RMCFusionReactorRemoveCellDoAfterEvent>(OnFusionReactorRemoveCellDoAfter);
        SubscribeLocalEvent<RMCFusionReactorComponent, RMCFusionReactorRepairDoAfterEvent>(OnFusionReactorRepairWeldingDoAfter);
        SubscribeLocalEvent<RMCFusionReactorComponent, RMCFusionReactorToggleDoAfterEvent>(OnFusionReactorToggleDoAfter);
        SubscribeLocalEvent<RMCFusionReactorComponent, RMCFusionReactorShutdownDoAfterEvent>(OnFusionReactorShutdownDoAfter);
        SubscribeLocalEvent<RMCFusionReactorComponent, RMCFusionReactorOverloadDoAfterEvent>(OnFusionReactorOverloadDoAfter);
        SubscribeLocalEvent<RMCFusionReactorComponent, InteractHandEvent>(OnFusionReactorInteractHand);
        SubscribeLocalEvent<RMCFusionReactorComponent, RMCFusionReactorStopOverloadDoAfterEvent>(OnFusionReactorStopOverloadDoAfter);
        SubscribeLocalEvent<RMCFusionReactorComponent, RMCFusionReactorDestroyDoAfterEvent>(OnFusionReactorDestroyDoAfter);
        SubscribeLocalEvent<RMCFusionReactorComponent, ExaminedEvent>(OnFusionReactorExamined);

        SubscribeLocalEvent<RMCReactorPoweredLightComponent, MapInitEvent>(OnReactorPoweredLightMapInit);
        SubscribeLocalEvent<RMCReactorPoweredLightComponent, EntParentChangedMessage>(OnReactorPoweredLightMoved);
        SubscribeLocalEvent<RMCReactorPoweredLightComponent, ComponentRemove>(OnReactorPoweredLightRemoved);
        SubscribeLocalEvent<RMCReactorPoweredLightComponent, EntityTerminatingEvent>(OnReactorPoweredLightRemoved);

        Subs.BuiEvents<RMCApcComponent>(RMCApcUiKey.Key,
            subs =>
            {
                subs.Event<RMCApcSetChannelBuiMsg>(OnApcSetChannelBuiMsg);
                subs.Event<RMCApcCoverBuiMsg>(OnApcCover);
                subs.Event<RMCApcMainBreakerBuiMsg>(OnApcMainBreaker);
                subs.Event<RMCApcChargeModeBuiMsg>(OnApcChargeMode);
            });

        Subs.BuiEvents<RMCSmesComponent>(RMCSmesUiKey.Key,
            subs =>
            {
                subs.Event<RMCSmesSetInputEnabledBuiMsg>(OnSmesSetInputEnabled);
                subs.Event<RMCSmesSetOutputEnabledBuiMsg>(OnSmesSetOutputEnabled);
                subs.Event<RMCSmesSetInputLimitBuiMsg>(OnSmesSetInputLimit);
                subs.Event<RMCSmesSetOutputLimitBuiMsg>(OnSmesSetOutputLimit);
            });
    }

    private RMCPowerStorageComponent? GetSmesStorage(Entity<RMCSmesComponent> smes)
    {
        if (smes.Comp.EmpDisabled || !_powerStorageQuery.TryComp(smes, out var storage))
            return null;

        return storage;
    }

    private void OnSmesSetInputEnabled(Entity<RMCSmesComponent> smes, ref RMCSmesSetInputEnabledBuiMsg args)
    {
        if (GetSmesStorage(smes) is not { } storage)
            return;

        storage.InputEnabled = args.Enabled;
        Dirty(smes.Owner, storage);
    }

    private void OnSmesSetOutputEnabled(Entity<RMCSmesComponent> smes, ref RMCSmesSetOutputEnabledBuiMsg args)
    {
        if (GetSmesStorage(smes) is not { } storage)
            return;

        storage.OutputEnabled = args.Enabled;
        Dirty(smes.Owner, storage);
    }

    private void OnSmesSetInputLimit(Entity<RMCSmesComponent> smes, ref RMCSmesSetInputLimitBuiMsg args)
    {
        if (!float.IsFinite(args.Watts) || GetSmesStorage(smes) is not { } storage)
            return;

        storage.InputLimit = Math.Clamp(args.Watts, 0, storage.MaxInput);
        Dirty(smes.Owner, storage);
    }

    private void OnSmesSetOutputLimit(Entity<RMCSmesComponent> smes, ref RMCSmesSetOutputLimitBuiMsg args)
    {
        if (!float.IsFinite(args.Watts) || GetSmesStorage(smes) is not { } storage)
            return;

        storage.OutputLimit = Math.Clamp(args.Watts, 0, storage.MaxOutput);
        Dirty(smes.Owner, storage);
    }

    public void SetPowerMode(Entity<RMCPowerReceiverComponent?> receiver, RMCPowerMode mode)
    {
        if (!Enum.IsDefined(mode) ||
            !_powerReceiverQuery.Resolve(receiver, ref receiver.Comp, false) ||
            receiver.Comp.RequestedMode == mode)
        {
            return;
        }

        receiver.Comp.RequestedMode = mode;
        receiver.Comp.Mode = IsPowered(receiver) ? mode : RMCPowerMode.Off;
        Dirty(receiver);
        ToUpdate.Add(receiver);
    }

    public bool AddOneOffEnergy(Entity<RMCPowerReceiverComponent?> receiver, float joules)
    {
        if (!float.IsFinite(joules) ||
            joules <= 0 ||
            !_powerReceiverQuery.Resolve(receiver, ref receiver.Comp, false))
        {
            return false;
        }

        SharedApcPowerReceiverComponent? apcReceiver = null;
        if (_powerReceiver.ResolveApc(receiver.Owner, ref apcReceiver) && !apcReceiver.NeedsPower)
            return false;

        if (_area.TryGetArea(receiver.Owner, out var area, out _) && area.Value.Comp.AlwaysPowered)
            return false;

        receiver.Comp.PendingOneOffEnergy += joules;
        return true;
    }

    public bool TryGetPowerNetwork(EntityUid uid, out RMCPowerNetworkKey key)
    {
        key = default;
        if (!_area.TryGetArea(uid, out var area, out _) || Transform(uid).MapUid is not { } map)
            return false;

        var powerNet = string.IsNullOrWhiteSpace(area.Value.Comp.PowerNet)
            ? "default"
            : area.Value.Comp.PowerNet;
        key = new RMCPowerNetworkKey(map, powerNet);
        return true;
    }

    public void SetSourceAvailablePower(Entity<RMCPowerSourceComponent?> source, float watts)
    {
        if (!float.IsFinite(watts) || !_powerSourceQuery.Resolve(source, ref source.Comp, false))
            return;

        source.Comp.AvailablePower = Math.Max(0, watts);
        Dirty(source);
    }

    public bool AddFusionCellFuel(Entity<RMCFusionCellComponent> cell, float fuel)
    {
        if (fuel <= 0 || cell.Comp.Fuel >= cell.Comp.MaxFuel)
            return false;

        cell.Comp.Fuel = Math.Min(cell.Comp.MaxFuel, cell.Comp.Fuel + fuel);
        cell.Comp.IsFresh = true;
        Dirty(cell);
        return true;
    }

    public virtual RMCPowerNetworkStats GetNetworkStats(RMCPowerNetworkKey key)
    {
        return default;
    }

    private void OnApcStartup(Entity<RMCApcComponent> ent, ref ComponentStartup args)
    {
        OffsetApcVisual(ent);
    }

    private void OnApcConstructionFrameStartup(Entity<RMCApcConstructionFrameComponent> ent, ref ComponentStartup args)
    {
        UpdateConstructionApcVisual(ent);
    }

    private void OnApcConstructionFrameUpdate<T>(Entity<RMCApcConstructionFrameComponent> ent, ref T args)
    {
        UpdateConstructionApcVisual(ent);
    }

    private void OnApcUpdate<T>(Entity<RMCApcComponent> ent, ref T args)
    {
        if (!TryComp(ent, out MetaDataComponent? metaData) ||
            metaData.EntityLifeStage < EntityLifeStage.MapInitialized)
        {
            return;
        }

        ToUpdate.Add(ent);
        ApcRegistryUpdated(ent);

        if (_net.IsClient)
            return;

        if (TerminatingOrDeleted(ent))
            return;

        if (_area.TryGetArea(ent, out _, out var areaProto))
            _metaData.SetEntityName(ent, Loc.GetString("rmc-apc-area-name", ("area", areaProto.Name)));

        _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.CellContainerSlot);

        UpdateApcAppearance(ent);
        OffsetApcVisual(ent);
    }

    private void OnApcMapInit(Entity<RMCApcComponent> ent, ref MapInitEvent args)
    {
        OnApcUpdate(ent, ref args);

        if (_net.IsClient || TerminatingOrDeleted(ent))
            return;

        var container = _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.CellContainerSlot);
        if (ent.Comp.StartingCell is { } startingCell &&
            container.ContainedEntity == null &&
            TrySpawnInContainer(startingCell, ent, ent.Comp.CellContainerSlot, out var cell))
        {
            ApcStartingCellSpawned(ent, cell.Value);
        }
    }

    protected virtual void ApcStartingCellSpawned(Entity<RMCApcComponent> ent, EntityUid cell)
    {
    }

    private void OnApcRemove<T>(Entity<RMCApcComponent> ent, ref T args)
    {
        ApcRegistryRemoved(ent);

        if (TerminatingOrDeleted(ent.Comp.Area))
            return;

        if (_areaPowerQuery.TryComp(ent.Comp.Area, out var map))
        {
            map.Apcs.Remove(ent);
            Dirty(ent.Comp.Area.Value, map);
            RefreshAreaPower((ent.Comp.Area.Value, map));
        }
    }

    private void RefreshAreaPower(Entity<RMCAreaPowerComponent> area)
    {
        foreach (var channel in Enum.GetValues<RMCPowerChannel>())
            PowerUpdated(area,
                channel,
                IsAreaPowered((area.Owner, (RMCAreaPowerComponent?) area.Comp), channel));
    }

    protected virtual void ApcRegistryUpdated(Entity<RMCApcComponent> ent)
    {
    }

    protected virtual void ApcRegistryRemoved(Entity<RMCApcComponent> ent)
    {
    }

    private void OnApcBreakage(Entity<RMCApcComponent> ent, ref BreakageEventArgs args)
    {
        BreakApc(ent);
    }

    private void BreakApc(Entity<RMCApcComponent> ent)
    {
        ent.Comp.Broken = true;
        ent.Comp.MainBreakerButton = false;
        CloseApcWiresPanel(ent);
        ent.Comp.WiresExposed = false;
        ent.Comp.MainPowerWirePulsed = false;
        SetAllApcChannels(ent, false);
        SpawnApcSparks(ent);
        Dirty(ent);

        UpdateApcAppearance(ent);
        ToUpdate.Add(ent);
    }

    private void OnApcInteractUsing(Entity<RMCApcComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || EntityManager.IsQueuedForDeletion(ent))
            return;

        var user = args.User;
        var used = args.Used;

        if (TryForceOpenBrokenApc(ent, user, used))
        {
            args.Handled = true;
            return;
        }

        if (ent.Comp.Cover == RMCApcCover.Closed &&
            (_tool.HasQuality(used, ent.Comp.RepairTool) ||
             ent.Comp.WiresExposed && (_tool.HasQuality(used, ent.Comp.CuttingTool) || _tool.HasQuality(used, PulsingTool))))
        {
            return;
        }

        if (!_skills.HasSkill(user, ent.Comp.Skill, ent.Comp.SkillLevel))
        {
            PopupApcSkillFail(ent, user);
            return;
        }

        if (TryUseApcFrame(ent, user, used) ||
            TryUseApcCrowbar(ent, user, used) ||
            TryUseApcCell(ent, user, used) ||
            TryUseApcAccess(ent, user, used) ||
            TryUseApcCable(ent, user, used) ||
            TryUseApcWirecutters(ent, user, used) ||
            TryUseApcElectronics(ent, user, used) ||
            TryUseApcScrewdriver(ent, user, used) ||
            TryUseApcWelder(ent, user, used))
        {
            args.Handled = true;
        }
    }

    private void OnApcInteractHand(Entity<RMCApcComponent> ent, ref InteractHandEvent args)
    {
        if (HasComp<XenoComponent>(args.User))
            return;

        if (ent.Comp.Cover == RMCApcCover.Closed ||
            !HasApcCell(ent))
            return;

        if (!_skills.HasSkill(args.User, ent.Comp.Skill, ent.Comp.SkillLevel))
        {
            PopupApcSkillFail(ent, args.User);
            return;
        }

        if (!_container.TryGetContainer(ent, ent.Comp.CellContainerSlot, out var container))
            return;

        foreach (var contained in container.ContainedEntities)
        {
            if (_container.Remove(contained, container))
            {
                _hands.TryPickupAnyHand(args.User, contained);

                ent.Comp.ChargePercentage = 0;
                Dirty(ent);

                UpdateApcAppearance(ent);
                ToUpdate.Add(ent);
                args.Handled = true;
                break;
            }
        }
    }

    private void OnApcActivatableUIOpenAttempt(Entity<RMCApcComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (!_skills.HasSkill(args.User, ent.Comp.Skill, ent.Comp.SkillLevel))
        {
            args.Cancel();
            PopupApcSkillFail(ent, args.User);
            return;
        }

        if (!CanApcOpenUi(ent))
            args.Cancel();
    }

    private void OnApcExamined(Entity<RMCApcComponent> ent, ref ExaminedEvent args)
    {
        if (HasComp<XenoComponent>(args.Examiner))
            return;

        using (args.PushGroup(nameof(RMCApcComponent)))
        {
            var hasCell = HasApcCell(ent);
            if (ent.Comp.Broken)
            {
                args.PushMarkup(Loc.GetString("rmc-apc-examine-broken-header"));
                if (ent.Comp.Cover == RMCApcCover.Closed)
                {
                    args.PushMarkup(Loc.GetString("rmc-apc-examine-broken"));
                    return;
                }

                if (hasCell)
                {
                    args.PushMarkup(Loc.GetString("rmc-apc-examine-broken-remove-cell"));
                    return;
                }

                var brokenNext = ent.Comp.Electronics switch
                {
                    RMCApcElectronics.Secured => Loc.GetString("rmc-apc-examine-broken-unsecure"),
                    RMCApcElectronics.Inserted => ent.Comp.TerminalInstalled
                        ? Loc.GetString("rmc-apc-examine-broken-cut-terminal")
                        : Loc.GetString("rmc-apc-examine-broken-remove-board"),
                    _ => ent.Comp.TerminalInstalled
                        ? Loc.GetString("rmc-apc-examine-broken-replace-or-cut")
                        : Loc.GetString("rmc-apc-examine-broken-replace-or-weld"),
                };
                args.PushMarkup(brokenNext);
                return;
            }

            if (ent.Comp.Cover != RMCApcCover.Closed)
            {
                if (ent.Comp.Electronics != RMCApcElectronics.Missing && ent.Comp.TerminalInstalled)
                {
                    var coverKey = ent.Comp.Cover == RMCApcCover.Removed
                        ? "rmc-apc-examine-cover-status-removed"
                        : "rmc-apc-examine-cover-status-open";
                    var cellKey = hasCell
                        ? "rmc-apc-examine-cell-status-installed"
                        : "rmc-apc-examine-cell-status-missing";
                    args.PushMarkup(Loc.GetString("rmc-apc-examine-open-status",
                        ("cover", Loc.GetString(coverKey)),
                        ("cell", Loc.GetString(cellKey))));
                }
                else if (ent.Comp.Electronics == RMCApcElectronics.Missing && ent.Comp.TerminalInstalled)
                {
                    args.PushMarkup(Loc.GetString("rmc-apc-examine-wires-no-electronics"));
                }
                else if (ent.Comp.Electronics != RMCApcElectronics.Missing && !ent.Comp.TerminalInstalled)
                {
                    args.PushMarkup(Loc.GetString("rmc-apc-examine-electronics-no-wires"));
                }
                else
                {
                    args.PushMarkup(Loc.GetString("rmc-apc-examine-no-electronics-no-wires"));
                }
            }
            else
            {
                args.PushMarkup(Loc.GetString(IsApcMaintenance(ent)
                    ? "rmc-apc-examine-closed-maint"
                    : "rmc-apc-examine-closed"));
            }

            if ((ent.Comp.MainPowerWireCut || ent.Comp.MainPowerWirePulsed) && !IsApcMaintenance(ent))
            {
                var wireFix = Loc.GetString(ent.Comp.MainPowerWireCut
                    ? "rmc-apc-examine-wire-fix-mend"
                    : "rmc-apc-examine-wire-fix-cut-mend");
                var faultKey = ent.Comp.Cover != RMCApcCover.Closed
                    ? "rmc-apc-examine-fault-cover-open"
                    : !ent.Comp.WiresExposed
                        ? "rmc-apc-examine-fault-panel-closed"
                        : "rmc-apc-examine-fault-wires-exposed";
                args.PushMarkup(Loc.GetString(faultKey, ("fix", wireFix)));
            }

            if (ent.Comp.Cover == RMCApcCover.Closed)
            {
                var closedNext = IsApcMaintenance(ent)
                    ? Loc.GetString("rmc-apc-examine-closed-next-maint")
                    : !ent.Comp.CoverLockedButton
                        ? Loc.GetString("rmc-apc-examine-closed-next-unlocked-cover")
                        : ent.Comp.WiresExposed
                            ? Loc.GetString("rmc-apc-examine-wires-exposed")
                            : ent.Comp.Locked
                                ? Loc.GetString("rmc-apc-examine-closed-next-locked")
                                : Loc.GetString("rmc-apc-examine-closed-next-disengage");
                args.PushMarkup(closedNext);
                return;
            }

            var openNext = ent.Comp.Electronics switch
            {
                RMCApcElectronics.Missing => ent.Comp.TerminalInstalled
                    ? Loc.GetString("rmc-apc-examine-open-none-terminal")
                    : Loc.GetString("rmc-apc-examine-open-none-noterminal", ("amount", ent.Comp.CableAmount)),
                RMCApcElectronics.Inserted => !ent.Comp.TerminalInstalled
                    ? Loc.GetString("rmc-apc-examine-open-installed-noterminal", ("amount", ent.Comp.CableAmount))
                    : hasCell
                        ? Loc.GetString("rmc-apc-examine-open-remove-cell")
                        : Loc.GetString("rmc-apc-examine-open-installed-terminal"),
                RMCApcElectronics.Secured => !hasCell
                    ? Loc.GetString("rmc-apc-examine-open-secured-nocell")
                    : ent.Comp.Cover == RMCApcCover.Open
                        ? Loc.GetString("rmc-apc-examine-cover-open-battery")
                        : Loc.GetString("rmc-apc-examine-cover-removed-battery"),
                _ => null,
            };

            if (openNext != null)
                args.PushMarkup(openNext);
        }
    }

    private void OnApcAttemptChangePanel(Entity<RMCApcComponent> ent, ref AttemptChangePanelEvent args)
    {
        if (args.Cancelled)
            return;

        if (args.Open || args.User == null)
            return;

        if (ent.Comp.Cover != RMCApcCover.Closed ||
            ent.Comp.Broken ||
            IsApcMaintenance(ent))
        {
            args.Cancelled = true;
        }
    }

    private void OnApcPanelChanged(Entity<RMCApcComponent> ent, ref PanelChangedEvent args)
    {
        ent.Comp.WiresExposed = args.Open;
        if (!args.Open)
            ResetApcXenoDamage(ent);
        else if (ent.Comp.XenoHits < ent.Comp.XenoExposeWiresMinHits)
            ent.Comp.XenoHits = ent.Comp.XenoExposeWiresMinHits;
        Dirty(ent);
        UpdateApcAppearance(ent);
    }

    private void OnApcInstallTerminalDoAfter(Entity<RMCApcComponent> ent, ref RMCApcInstallTerminalDoAfterEvent args)
    {
        if (!CanFinishApcWork(ent, args) || args.Used is not { } used)
            return;

        args.Handled = true;

        if (ent.Comp.Cover == RMCApcCover.Closed ||
            ent.Comp.TerminalInstalled ||
            ent.Comp.Electronics == RMCApcElectronics.Secured ||
            !TryComp(used, out StackComponent? stack) ||
            stack.StackTypeId != ent.Comp.CableStack ||
            stack.Count < ent.Comp.CableAmount)
        {
            return;
        }

        if (TryApcElectrocute(ent, args.User, siemensCoeff: 1f))
            return;

        if (!_stack.Use(used, ent.Comp.CableAmount, stack))
            return;

        ent.Comp.TerminalInstalled = true;
        Dirty(ent);
        UpdateApcAppearance(ent);
    }

    private void OnApcRemoveTerminalDoAfter(Entity<RMCApcComponent> ent, ref RMCApcRemoveTerminalDoAfterEvent args)
    {
        if (!CanFinishApcWork(ent, args) || args.Used is not { } used || !_tool.HasQuality(used, ent.Comp.CuttingTool))
            return;

        args.Handled = true;

        if (ent.Comp.Cover == RMCApcCover.Closed ||
            !ent.Comp.TerminalInstalled ||
            ent.Comp.Electronics == RMCApcElectronics.Secured)
        {
            return;
        }

        if (TryApcElectrocute(ent, args.User, siemensCoeff: 1f))
            return;

        ent.Comp.TerminalInstalled = false;
        if (_net.IsServer)
            SpawnNextToOrDrop(ent.Comp.CablePrototype, ent);

        Dirty(ent);
        UpdateApcAppearance(ent);
    }

    private void OnApcInstallElectronicsDoAfter(Entity<RMCApcComponent> ent, ref RMCApcInstallElectronicsDoAfterEvent args)
    {
        if (!CanFinishApcWork(ent, args) || args.Used is not { } used)
            return;

        args.Handled = true;

        if (ent.Comp.Cover == RMCApcCover.Closed ||
            ent.Comp.Broken ||
            ent.Comp.Electronics != RMCApcElectronics.Missing ||
            Prototype(used)?.ID != ent.Comp.ElectronicsPrototype.Id)
        {
            return;
        }

        if (_net.IsServer)
            QueueDel(used);

        ent.Comp.Electronics = RMCApcElectronics.Inserted;
        Dirty(ent);
        UpdateApcAppearance(ent);
    }

    private void OnApcRemoveElectronicsDoAfter(Entity<RMCApcComponent> ent, ref RMCApcRemoveElectronicsDoAfterEvent args)
    {
        if (!CanFinishApcWork(ent, args) || args.Used is not { } used || !_tool.HasQuality(used, ent.Comp.CrowbarTool))
            return;

        args.Handled = true;

        if (ent.Comp.Cover == RMCApcCover.Closed ||
            ent.Comp.Electronics != RMCApcElectronics.Inserted ||
            ent.Comp.TerminalInstalled ||
            HasApcCell(ent))
        {
            return;
        }

        var broken = ent.Comp.Broken;
        ent.Comp.Electronics = RMCApcElectronics.Missing;
        if (_net.IsServer && !broken)
            SpawnNextToOrDrop(ent.Comp.ElectronicsPrototype, ent);

        Dirty(ent);
        UpdateApcAppearance(ent);
    }

    private void OnApcSecureElectronicsDoAfter(Entity<RMCApcComponent> ent, ref RMCApcSecureElectronicsDoAfterEvent args)
    {
        if (!CanFinishApcWork(ent, args) || args.Used is not { } used || !_tool.HasQuality(used, ent.Comp.RepairTool))
            return;

        args.Handled = true;

        if (ent.Comp.Cover == RMCApcCover.Closed ||
            ent.Comp.Broken ||
            HasApcCell(ent) ||
            !ent.Comp.TerminalInstalled ||
            ent.Comp.Electronics != RMCApcElectronics.Inserted)
        {
            return;
        }

        ent.Comp.Electronics = RMCApcElectronics.Secured;
        Dirty(ent);
        UpdateApcAppearance(ent);
        ToUpdate.Add(ent);
    }

    private void OnApcUnsecureElectronicsDoAfter(Entity<RMCApcComponent> ent, ref RMCApcUnsecureElectronicsDoAfterEvent args)
    {
        if (!CanFinishApcWork(ent, args) || args.Used is not { } used || !_tool.HasQuality(used, ent.Comp.RepairTool))
            return;

        args.Handled = true;

        if (ent.Comp.Cover == RMCApcCover.Closed ||
            ent.Comp.Broken ||
            HasApcCell(ent) ||
            ent.Comp.Electronics != RMCApcElectronics.Secured)
        {
            return;
        }

        ent.Comp.Electronics = RMCApcElectronics.Inserted;
        Dirty(ent);
        UpdateApcAppearance(ent);
        ToUpdate.Add(ent);
    }

    private void OnApcRepairFrameDoAfter(Entity<RMCApcComponent> ent, ref RMCApcRepairFrameDoAfterEvent args)
    {
        if (!CanFinishApcWork(ent, args) || args.Used is not { } used)
            return;

        if (!ent.Comp.Broken ||
            ent.Comp.Cover == RMCApcCover.Closed ||
            ent.Comp.Electronics != RMCApcElectronics.Missing ||
            HasApcCell(ent) ||
            !HasComp<RMCApcFrameComponent>(used))
        {
            return;
        }

        args.Handled = true;
        if (_net.IsServer)
            QueueDel(used);

        ent.Comp.Broken = false;
        if (ent.Comp.Cover == RMCApcCover.Removed)
            ent.Comp.Cover = RMCApcCover.Open;

        ResetApcXenoDamage(ent);

        if (TryComp(ent, out DamageableComponent? damageable))
            _damageable.SetAllDamage(ent, damageable, FixedPoint2.Zero);

        Dirty(ent);
        UpdateApcAppearance(ent);
        ToUpdate.Add(ent);
    }

    private void OnApcDeconstructDoAfter(Entity<RMCApcComponent> ent, ref RMCApcDeconstructDoAfterEvent args)
    {
        if (!CanFinishApcWork(ent, args) || args.Used is not { } used || !_tool.HasQuality(used, ent.Comp.WeldingTool))
            return;

        if (ent.Comp.Cover == RMCApcCover.Closed ||
            ent.Comp.TerminalInstalled ||
            ent.Comp.Electronics != RMCApcElectronics.Missing ||
            HasApcCell(ent))
        {
            return;
        }

        args.Handled = true;
        if (_net.IsServer)
        {
            var proto = ent.Comp.Broken || ent.Comp.Cover == RMCApcCover.Removed
                ? ApcScrap
                : ent.Comp.FramePrototype;
            SpawnNextToOrDrop(proto, ent);
            QueueDel(ent);
        }
    }

    private bool CanFinishApcWork(Entity<RMCApcComponent> ent, SimpleDoAfterEvent args)
    {
        return !args.Cancelled &&
               !args.Handled &&
               !EntityManager.IsQueuedForDeletion(ent) &&
               args.Used is { } used &&
               !EntityManager.IsQueuedForDeletion(used) &&
               _hands.IsHolding(args.User, used) &&
               _interaction.InRangeUnobstructed(args.User, ent.Owner) &&
               _skills.HasSkill(args.User, ent.Comp.Skill, ent.Comp.SkillLevel);
    }

    private bool TryForceOpenBrokenApc(Entity<RMCApcComponent> ent, EntityUid user, EntityUid used)
    {
        if (!ent.Comp.Broken ||
            ent.Comp.Cover != RMCApcCover.Closed ||
            (!_tool.HasQuality(used, ent.Comp.CrowbarTool) &&
             !_tool.HasQuality(used, ent.Comp.WrenchTool) &&
             (!TryComp(used, out MeleeWeaponComponent? melee) || melee.Damage.GetTotal() < FixedPoint2.New(5))))
        {
            return false;
        }

        ent.Comp.Cover = RMCApcCover.Removed;
        ent.Comp.CoverLockedButton = false;
        Dirty(ent);
        UpdateApcAppearance(ent);
        _popup.PopupClient(Loc.GetString("rmc-apc-knock-cover-off", ("apc", ent)), ent, user);
        return true;
    }

    private bool TryUseApcFrame(Entity<RMCApcComponent> ent, EntityUid user, EntityUid used)
    {
        if (!HasComp<RMCApcFrameComponent>(used))
            return false;

        if (!ent.Comp.Broken)
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-repair-frame-not-needed", ("apc", ent)), ent, user, SmallCaution);
            return true;
        }

        if (ent.Comp.Cover == RMCApcCover.Closed)
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-damaged-cover-in-way", ("apc", ent)), ent, user, SmallCaution);
            return true;
        }

        if (ent.Comp.Electronics != RMCApcElectronics.Missing)
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-remove-damaged-electronics-first", ("apc", ent)), ent, user, SmallCaution);
            return true;
        }

        if (HasApcCell(ent))
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-remove-battery-first", ("apc", ent)), ent, user, SmallCaution);
            return true;
        }

        return TryStartApcDoAfter(ent, user, used, ent.Comp.RepairFrameDelay, new RMCApcRepairFrameDoAfterEvent());
    }

    private bool TryUseApcCrowbar(Entity<RMCApcComponent> ent, EntityUid user, EntityUid used)
    {
        if (!_tool.HasQuality(used, ent.Comp.CrowbarTool))
            return false;

        if (ent.Comp.Cover == RMCApcCover.Closed)
        {
            if (ent.Comp.Broken)
            {
                _popup.PopupClient(Loc.GetString("rmc-apc-damaged-cover-knock-loose", ("apc", ent)), ent, user, SmallCaution);
                return true;
            }

            if (ent.Comp.CoverLockedButton && !IsApcMaintenance(ent))
            {
                var message = ent.Comp.WiresExposed
                    ? Loc.GetString("rmc-apc-cover-lock-still-engaged")
                    : Loc.GetString("rmc-apc-cover-locked");
                _popup.PopupClient(message, user, user, MediumCaution);
                return true;
            }

            ent.Comp.Cover = RMCApcCover.Open;
            CloseApcWiresPanel(ent);
            ent.Comp.WiresExposed = false;
            Dirty(ent);
            UpdateApcAppearance(ent);
            return true;
        }

        if (ent.Comp.Electronics == RMCApcElectronics.Inserted)
        {
            if (HasApcCell(ent))
            {
                _popup.PopupClient(Loc.GetString("rmc-apc-remove-battery-first", ("apc", ent)), ent, user, SmallCaution);
                return true;
            }

            if (ent.Comp.TerminalInstalled)
            {
                _popup.PopupClient(Loc.GetString("rmc-apc-disconnect-terminal-first", ("apc", ent)), ent, user, SmallCaution);
                return true;
            }

            if (TryStartApcDoAfter(ent, user, used, ent.Comp.RemoveElectronicsDelay, new RMCApcRemoveElectronicsDoAfterEvent()))
            {
                PlayApcSound(ent, ent.Comp.CrowbarSound, user);
                return true;
            }

            return false;
        }

        if (ent.Comp.Cover == RMCApcCover.Removed &&
            ent.Comp.Electronics == RMCApcElectronics.Secured)
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-unsecure-electronics-first", ("apc", ent)), ent, user, SmallCaution);
            return true;
        }

        if (ent.Comp.Cover == RMCApcCover.Open)
        {
            ent.Comp.Cover = RMCApcCover.Closed;
            Dirty(ent);
            UpdateApcAppearance(ent);
        }
        else
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-cover-missing", ("apc", ent)), ent, user, SmallCaution);
        }

        return true;
    }

    private bool TryUseApcCell(Entity<RMCApcComponent> ent, EntityUid user, EntityUid used)
    {
        if (!HasComp<PowerCellComponent>(used))
            return false;

        if (ent.Comp.Cover == RMCApcCover.Closed ||
            ent.Comp.Broken ||
            IsApcMaintenance(ent))
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-battery-connector-not-ready", ("apc", ent)), ent, user, SmallCaution);
            return true;
        }

        var container = _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.CellContainerSlot);
        if (container.ContainedEntity != null)
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-already-has-battery", ("apc", ent)), ent, user, SmallCaution);
            return true;
        }

        _hands.TryDropIntoContainer(user, used, container);
        if (container.ContainedEntity != null)
        {
            Dirty(ent);
            UpdateApcAppearance(ent);
            ToUpdate.Add(ent);
        }

        return true;
    }

    private bool TryUseApcAccess(Entity<RMCApcComponent> ent, EntityUid user, EntityUid used)
    {
        if (!TryComp(ent, out AccessReaderComponent? reader))
            return false;

        var looksLikeAccessItem = TryComp(used, out AccessComponent? _) ||
                                  _accessReader.IsAllowed(used, ent, reader);
        if (!looksLikeAccessItem)
        {
            return false;
        }

        if (ent.Comp.Cover != RMCApcCover.Closed ||
            ent.Comp.WiresExposed ||
            ent.Comp.Broken ||
            IsApcMaintenance(ent))
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-nothing-happens", ("apc", ent)), ent, user, SmallCaution);
            return true;
        }

        if (!_accessReader.IsAllowed(used, ent, reader))
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-access-denied", ("apc", ent)), ent, user, SmallCaution);
            return true;
        }

        ent.Comp.Locked = !ent.Comp.Locked;
        Dirty(ent);
        UpdateApcAppearance(ent);
        return true;
    }

    private bool TryUseApcCable(Entity<RMCApcComponent> ent, EntityUid user, EntityUid used)
    {
        if (!TryComp(used, out StackComponent? stack) ||
            stack.StackTypeId != ent.Comp.CableStack)
        {
            return false;
        }

        if (ent.Comp.Cover == RMCApcCover.Closed ||
            ent.Comp.TerminalInstalled ||
            ent.Comp.Electronics == RMCApcElectronics.Secured)
        {
            return false;
        }

        if (stack.Count < ent.Comp.CableAmount)
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-need-cable", ("amount", ent.Comp.CableAmount)), ent, user, SmallCaution);
            return true;
        }

        if (TryStartApcDoAfter(ent, user, used, ent.Comp.InstallTerminalDelay, new RMCApcInstallTerminalDoAfterEvent()))
        {
            PlayApcSound(ent, ent.Comp.DeconstructSound, user);
            return true;
        }

        return false;
    }

    private bool TryUseApcWirecutters(Entity<RMCApcComponent> ent, EntityUid user, EntityUid used)
    {
        if (!_tool.HasQuality(used, ent.Comp.CuttingTool))
            return false;

        if (ent.Comp.Cover == RMCApcCover.Closed ||
            !ent.Comp.TerminalInstalled ||
            ent.Comp.Electronics == RMCApcElectronics.Secured)
        {
            return false;
        }

        if (TryStartApcDoAfter(ent, user, used, ent.Comp.RemoveTerminalDelay, new RMCApcRemoveTerminalDoAfterEvent()))
        {
            PlayApcSound(ent, ent.Comp.DeconstructSound, user);
            return true;
        }

        return false;
    }

    private bool TryUseApcElectronics(Entity<RMCApcComponent> ent, EntityUid user, EntityUid used)
    {
        if (Prototype(used)?.ID != ent.Comp.ElectronicsPrototype.Id)
            return false;

        if (ent.Comp.Cover == RMCApcCover.Closed)
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-open-cover-first", ("apc", ent)), ent, user, SmallCaution);
            return true;
        }

        if (ent.Comp.Broken)
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-damaged-frame-no-new-module", ("apc", ent)), ent, user, SmallCaution);
            return true;
        }

        if (ent.Comp.Electronics != RMCApcElectronics.Missing)
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-already-has-module", ("apc", ent)), ent, user, SmallCaution);
            return true;
        }

        if (TryStartApcDoAfter(ent, user, used, ent.Comp.InstallElectronicsDelay, new RMCApcInstallElectronicsDoAfterEvent()))
        {
            PlayApcSound(ent, ent.Comp.DeconstructSound, user);
            return true;
        }

        return false;
    }

    private bool TryUseApcScrewdriver(Entity<RMCApcComponent> ent, EntityUid user, EntityUid used)
    {
        if (!_tool.HasQuality(used, ent.Comp.RepairTool))
            return false;

        if (ent.Comp.Cover == RMCApcCover.Closed)
            return false;

        if (HasApcCell(ent))
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-remove-battery-first", ("apc", ent)), ent, user, SmallCaution);
            return true;
        }

        switch (ent.Comp.Electronics)
        {
            case RMCApcElectronics.Secured:
                ent.Comp.Electronics = RMCApcElectronics.Inserted;
                PlayApcSound(ent, ent.Comp.ScrewdriverSound, user);
                Dirty(ent);
                UpdateApcAppearance(ent);
                ToUpdate.Add(ent);
                return true;
            case RMCApcElectronics.Inserted when !ent.Comp.TerminalInstalled:
                _popup.PopupClient(Loc.GetString("rmc-apc-terminal-not-connected", ("apc", ent)), ent, user, SmallCaution);
                return true;
            case RMCApcElectronics.Inserted:
                ent.Comp.Electronics = RMCApcElectronics.Secured;
                PlayApcSound(ent, ent.Comp.ScrewdriverSound, user);
                Dirty(ent);
                UpdateApcAppearance(ent);
                ToUpdate.Add(ent);
                return true;
            default:
                _popup.PopupClient(Loc.GetString("rmc-apc-nothing-to-secure", ("apc", ent)), ent, user, SmallCaution);
                return true;
        }
    }

    private bool TryUseApcWelder(Entity<RMCApcComponent> ent, EntityUid user, EntityUid used)
    {
        if (!_tool.HasQuality(used, ent.Comp.WeldingTool))
            return false;

        if (ent.Comp.Cover == RMCApcCover.Closed ||
            ent.Comp.TerminalInstalled ||
            ent.Comp.Electronics != RMCApcElectronics.Missing ||
            HasApcCell(ent))
        {
            return false;
        }

        if (_tool.UseTool(
                used,
                user,
                ent,
                ent.Comp.DeconstructDelay,
                new[] { ent.Comp.WeldingTool.Id },
                new RMCApcDeconstructDoAfterEvent(),
                out _,
                duplicateCondition: DuplicateConditions.SameTool))
        {
            PlayApcSound(ent, ent.Comp.WelderSound, user);
            return true;
        }

        return false;
    }

    private void PlayApcSound(Entity<RMCApcComponent> ent, SoundSpecifier sound, EntityUid user)
    {
        _audio.PlayPredicted(sound, ent, user);
    }

    private bool TryStartApcDoAfter(Entity<RMCApcComponent> ent, EntityUid user, EntityUid used, TimeSpan delay, SimpleDoAfterEvent ev)
    {
        var scaledDelay = delay * _skills.GetSkillDelayMultiplier(user, ent.Comp.Skill);
        var doAfter = new DoAfterArgs(EntityManager, user, scaledDelay, ev, ent, used: used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            RequireCanInteract = true,
            DuplicateCondition = DuplicateConditions.SameTool,
        };

        return _doAfter.TryStartDoAfter(doAfter);
    }

    private bool HasApcCell(Entity<RMCApcComponent> ent)
    {
        return _container.TryGetContainer(ent, ent.Comp.CellContainerSlot, out var container) &&
               container.ContainedEntities.Count > 0;
    }

    public bool CanApcOperate(EntityUid uid, RMCApcComponent? comp = null)
    {
        if (!_apcQuery.Resolve(uid, ref comp, false))
            return false;

        return !comp.Broken &&
               comp.TerminalInstalled &&
               comp.Electronics == RMCApcElectronics.Secured &&
               comp.MainBreakerButton &&
               !comp.MainPowerWireCut &&
               !comp.MainPowerWirePulsed;
    }

    private bool CanApcOpenUi(Entity<RMCApcComponent> ent)
    {
        return ent.Comp.Cover == RMCApcCover.Closed &&
               !ent.Comp.WiresExposed &&
               !ent.Comp.Broken &&
               ent.Comp.TerminalInstalled &&
               ent.Comp.Electronics == RMCApcElectronics.Secured;
    }

    private bool IsApcMaintenance(Entity<RMCApcComponent> ent)
    {
        return !ent.Comp.TerminalInstalled ||
               ent.Comp.Electronics != RMCApcElectronics.Secured;
    }

    private void PopupApcSkillFail(Entity<RMCApcComponent> ent, EntityUid user)
    {
        _popup.PopupClient(Loc.GetString("rmc-apc-skill-fail", ("apc", ent)), ent, user, SmallCaution);
    }

    protected void UpdateApcAppearance(Entity<RMCApcComponent> ent)
    {
        var state = GetApcVisualState(ent);
        ent.Comp.State = state;

        _appearance.SetData(ent, RMCApcVisualsLayers.Layer, state);
        _appearance.SetData(ent, RMCApcVisualsLayers.Lock, ent.Comp.Locked);
        Pointlight.SetEnabled(ent, state is RMCApcState.Working or RMCApcState.WorkingBreakerOff);
        UpdateApcChannelVisuals(ent);
        Dirty(ent);
    }

    private void CloseApcWiresPanel(Entity<RMCApcComponent> ent)
    {
        if (TryComp(ent, out WiresPanelComponent? panel) && panel.Open)
            _wires.TogglePanel(ent, panel, false);
    }

    private RMCApcState GetApcVisualState(Entity<RMCApcComponent> ent)
    {
        var hasCell = HasApcCell(ent);
        var maint = IsApcMaintenance(ent);

        if (ent.Comp.Cover == RMCApcCover.Open)
        {
            if (maint || ent.Comp.Broken)
                return RMCApcState.OpenMaintenance;

            return hasCell ? RMCApcState.CoverOpenBattery : RMCApcState.CoverOpenNoBattery;
        }

        if (ent.Comp.Cover == RMCApcCover.Removed)
            return hasCell ? RMCApcState.CoverRemovedBattery : RMCApcState.CoverRemovedNoBattery;

        if (ent.Comp.Broken)
            return RMCApcState.Broken;

        if (ent.Comp.WiresExposed)
            return RMCApcState.WiresExposed;

        if (maint)
            return RMCApcState.ClosedMaintenance;

        return ent.Comp.MainBreakerButton
            ? RMCApcState.Working
            : RMCApcState.WorkingBreakerOff;
    }

    private void UpdateApcChannelVisuals(Entity<RMCApcComponent> apc)
    {
        UpdateApcChannelVisual(apc, RMCPowerChannel.Equipment);
        UpdateApcChannelVisual(apc, RMCPowerChannel.Lighting);
        UpdateApcChannelVisual(apc, RMCPowerChannel.Environment);
    }

    private void UpdateApcChannelVisual(Entity<RMCApcComponent> apc, RMCPowerChannel channel)
    {
        var visual = GetApcChannelVisualState(apc.Comp.Channels[(int) channel]);
        switch (channel)
        {
            case RMCPowerChannel.Equipment:
                _appearance.SetData(apc, RMCApcVisualsLayers.EquipmentChannel, visual);
                break;
            case RMCPowerChannel.Lighting:
                _appearance.SetData(apc, RMCApcVisualsLayers.LightingChannel, visual);
                break;
            case RMCPowerChannel.Environment:
                _appearance.SetData(apc, RMCApcVisualsLayers.EnvironmentChannel, visual);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(channel), channel, null);
        }
    }

    protected static RMCApcChannelVisualState GetApcChannelVisualState(RMCApcChannel channel)
    {
        return channel.Button switch
        {
            RMCApcButtonState.Off => RMCApcChannelVisualState.ManualOff,
            RMCApcButtonState.On => channel.On
                ? RMCApcChannelVisualState.ManualOn
                : RMCApcChannelVisualState.ManualOff,
            RMCApcButtonState.Auto => channel.On
                ? RMCApcChannelVisualState.AutoOn
                : RMCApcChannelVisualState.AutoOff,
            _ => throw new ArgumentOutOfRangeException(nameof(channel.Button), channel.Button, null),
        };
    }

    protected void SetAllApcChannels(Entity<RMCApcComponent> apc, bool on)
    {
        for (var i = 0; i < apc.Comp.Channels.Length; i++)
        {
            apc.Comp.Channels[i].On = on;
        }

        UpdateApcChannelVisuals(apc);

        if (!_areaPowerQuery.TryComp(apc.Comp.Area, out var area))
            return;

        for (var i = 0; i < apc.Comp.Channels.Length; i++)
        {
            PowerUpdated((apc.Comp.Area!.Value, area), (RMCPowerChannel) i, on);
        }
    }

    public void SetApcMainPowerWireCut(Entity<RMCApcComponent?> ent, bool cut)
    {
        if (!_apcQuery.Resolve(ent, ref ent.Comp, false))
            return;

        ent.Comp.MainPowerWireCut = cut;
        if (!cut)
            ResetApcXenoDamage((ent.Owner, ent.Comp));
        Dirty(ent);
        ToUpdate.Add(ent);
    }

    public void SetApcMainPowerWirePulsed(Entity<RMCApcComponent?> ent, bool pulsed)
    {
        if (!_apcQuery.Resolve(ent, ref ent.Comp, false))
            return;

        ent.Comp.MainPowerWirePulsed = pulsed;
        Dirty(ent);
        ToUpdate.Add(ent);
    }

    public void SetApcIdScannerWireCut(Entity<RMCApcComponent?> ent, bool cut)
    {
        if (!_apcQuery.Resolve(ent, ref ent.Comp, false))
            return;

        ent.Comp.IdScannerWireCut = cut;
        Dirty(ent);
    }

    public void PulseApcIdScanner(Entity<RMCApcComponent?> ent)
    {
        if (!_apcQuery.Resolve(ent, ref ent.Comp, false))
            return;

        ent.Comp.Locked = false;
        Dirty(ent);
        UpdateApcAppearance((ent.Owner, ent.Comp));
    }

    public void ResetApcIdScannerPulse(Entity<RMCApcComponent?> ent)
    {
        if (!_apcQuery.Resolve(ent, ref ent.Comp, false) ||
            ent.Comp.IdScannerWireCut)
        {
            return;
        }

        ent.Comp.Locked = true;
        Dirty(ent);
        UpdateApcAppearance((ent.Owner, ent.Comp));
    }

    protected virtual void OnReceiverMapInit(Entity<RMCPowerReceiverComponent> ent, ref MapInitEvent args)
    {
        OnReceiverUpdate(ent, ref args);
    }

    private void OnReceiverUpdate<T>(Entity<RMCPowerReceiverComponent> ent, ref T args)
    {
        ToUpdate.Add(ent);
    }

    private void OnReceiverDoorStateChanged(Entity<RMCPowerReceiverComponent> ent, ref DoorStateChangedEvent args)
    {
        if (args.State is DoorState.Closing or DoorState.Opening && ent.Comp.DoorMovementEnergy > 0)
            AddOneOffEnergy((ent.Owner, ent.Comp), ent.Comp.DoorMovementEnergy);

        var mode = args.State is DoorState.Closing or DoorState.Opening or DoorState.Denying or DoorState.Emagging
            ? RMCPowerMode.Active
            : RMCPowerMode.Idle;
        SetPowerMode((ent.Owner, ent.Comp), mode);
    }

    private void OnReceiverItemToggled(Entity<RMCPowerReceiverComponent> ent, ref ItemToggledEvent args)
    {
        SetPowerMode((ent.Owner, ent.Comp), args.Activated ? RMCPowerMode.Active : RMCPowerMode.Idle);
    }

    private void OnReceiverRemove<T>(Entity<RMCPowerReceiverComponent> ent, ref T args)
    {
        if (!_areaPowerQuery.TryComp(ent.Comp.Area, out var area) || TerminatingOrDeleted(ent.Comp.Area))
        {
            return;
        }

        if (GetAreaReceivers((ent.Comp.Area.Value, area), ent.Comp.Channel).Remove(ent))
            area.Load[(int) ent.Comp.Channel] = Math.Max(0, area.Load[(int) ent.Comp.Channel] - ent.Comp.LastLoad);

        Dirty(ent.Comp.Area.Value, area);
        if (!TerminatingOrDeleted(ent))
        {
            var ev = new PowerChangedEvent(false, 0);
            UpdateReceiverPower(ent, ref ev);
        }
    }

    private void OnFusionReactorUnpaused(Entity<RMCFusionReactorComponent> ent, ref EntityUnpausedEvent args)
    {
        // Zero marks an unscheduled timer and must stay zero on the first map initialization.
        if (ent.Comp.NextRampAt != TimeSpan.Zero)
            ent.Comp.NextRampAt += args.PausedTime;
        if (ent.Comp.NextFuelUseAt != TimeSpan.Zero)
            ent.Comp.NextFuelUseAt += args.PausedTime;
        if (ent.Comp.NextFailureCheckAt != TimeSpan.Zero)
            ent.Comp.NextFailureCheckAt += args.PausedTime;
        if (ent.Comp.OverloadNextFeedbackAt != TimeSpan.Zero)
            ent.Comp.OverloadNextFeedbackAt += args.PausedTime;
    }

    private void OnFusionReactorMapInit(Entity<RMCFusionReactorComponent> ent, ref MapInitEvent args)
    {
        _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.CellContainerSlot);
        if (ent.Comp.StartingCell is { } startingCell)
            TrySpawnInContainer(startingCell, ent, ent.Comp.CellContainerSlot, out _);

        if (ent.Comp.RandomizeDamage)
        {
            var random = _random.NextDouble();
            if (random < 0.5)
                ent.Comp.State = RMCFusionReactorState.Weld;
            else if (random < 0.85)
                ent.Comp.State = RMCFusionReactorState.Wire;
            else
                ent.Comp.State = RMCFusionReactorState.Wrench;

            Dirty(ent);
        }

        UpdateAppearance(ent);
        TrackReactor(ent);
        ReactorUpdated(ent);
    }

    private void OnFusionReactorMoved(Entity<RMCFusionReactorComponent> ent, ref EntParentChangedMessage args)
    {
        TrackReactor(ent);
    }

    private void OnFusionReactorRemoved<T>(Entity<RMCFusionReactorComponent> ent, ref T args)
    {
        RemoveTrackedEntity(_reactorsByMap, ent);
    }

    private void OnFusionReactorInteractUsing(Entity<RMCFusionReactorComponent> ent, ref InteractUsingEvent args)
    {
        var user = args.User;
        var used = args.Used;

        args.Handled = true;
        if (HasActiveFusionReactorDoAfter(user))
            return;

        var container = _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.CellContainerSlot);
        if (HasComp<RMCFusionCellComponent>(used))
        {
            if (container.ContainedEntity != null)
            {
                var msg = Loc.GetString("rmc-fusion-reactor-insert-already-has-cell", ("reactor", ent));
                _popup.PopupClient(msg, ent, user, SmallCaution);
                return;
            }

            var ev = new RMCFusionReactorCellDoAfterEvent();
            var delay = ent.Comp.CellDelay * _skills.GetSkillDelayMultiplier(user, ent.Comp.Skill);
            var doAfter = new DoAfterArgs(EntityManager, user, delay, ev, ent, used: used)
            {
                BreakOnMove = true,
                DuplicateCondition = DuplicateConditions.SameEvent,
            };

            if (_doAfter.TryStartDoAfter(doAfter))
            {
                var msg = Loc.GetString("rmc-fusion-reactor-insert-start-self", ("cell", used), ("reactor", ent));
                _popup.PopupClient(msg, ent, user);
            }
        }
        else if (_tool.HasQuality(used, ent.Comp.CrowbarQuality))
        {
            if (container.ContainedEntity == null)
            {
                var msg = Loc.GetString("rmc-fusion-reactor-remove-none", ("reactor", ent));
                _popup.PopupClient(msg, ent, user, SmallCaution);
                return;
            }

            var ev = new RMCFusionReactorRemoveCellDoAfterEvent();
            var delay = ent.Comp.CellDelay * _skills.GetSkillDelayMultiplier(user, ent.Comp.Skill);
            var doAfter = new DoAfterArgs(EntityManager, user, delay, ev, ent, used: used)
            {
                BreakOnMove = true,
                DuplicateCondition = DuplicateConditions.SameEvent,
            };

            if (_doAfter.TryStartDoAfter(doAfter))
            {
                var msg = Loc.GetString("rmc-fusion-reactor-remove-start-self",
                    ("cell", container.ContainedEntity.Value),
                    ("reactor", ent));
                _popup.PopupClient(msg, ent, user);
            }
        }
        else if (_tool.HasQuality(used, ent.Comp.OverloadQuality))
        {
            TryStartFusionReactorOverload(ent, user, used);
        }
        else if (_tool.HasQuality(used, ent.Comp.WeldingQuality))
        {
            TryRepair(ent, user, used, RMCFusionReactorState.Weld);
        }
        else if (_tool.HasQuality(used, ent.Comp.CuttingQuality))
        {
            TryRepair(ent, user, used, RMCFusionReactorState.Wire);
        }
        else if (_tool.HasQuality(used, ent.Comp.WrenchQuality))
        {
            TryRepair(ent, user, used, RMCFusionReactorState.Wrench);
        }
        else if (TryComp<RMCDeviceBreakerComponent>(used, out var breaker) && ent.Comp.State != RMCFusionReactorState.Weld)
        {
            var doafter = new DoAfterArgs(EntityManager, args.User, breaker.DoAfterTime, new RMCDeviceBreakerDoAfterEvent(), args.Used, args.Target, args.Used)
            {
                BreakOnMove = true,
                RequireCanInteract = true,
                BreakOnHandChange = true,
                DuplicateCondition = DuplicateConditions.SameTool
            };

            _doAfter.TryStartDoAfter(doafter);
            return;
        }
    }

    private void OnFusionReactorCellDoAfter(Entity<RMCFusionReactorComponent> ent, ref RMCFusionReactorCellDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used)
            return;

        args.Handled = true;

        var user = args.User;
        var container = _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.CellContainerSlot);
        string msg;
        if (!_container.Insert(used, container))
        {
            msg = Loc.GetString("rmc-fusion-reactor-insert-fail-self", ("cell", used), ("reactor", ent));
            _popup.PopupClient(msg, ent, user, SmallCaution);
            return;
        }

        msg = Loc.GetString("rmc-fusion-reactor-insert-finish-self", ("cell", used), ("reactor", ent));
        _popup.PopupClient(msg, ent, user);

        UpdateAppearance(ent);
    }

    private void OnFusionReactorRemoveCellDoAfter(Entity<RMCFusionReactorComponent> ent, ref RMCFusionReactorRemoveCellDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        var user = args.User;
        var container = _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.CellContainerSlot);
        string msg;
        if (container.ContainedEntity is not { } cell)
        {
            msg = Loc.GetString("rmc-fusion-reactor-remove-none", ("reactor", ent));
            _popup.PopupClient(msg, ent, user, SmallCaution);
            return;
        }

        if (_container.Remove(cell, container))
            _hands.TryPickupAnyHand(user, cell);

        SetFusionReactorOverloaded(ent, false, user);

        msg = Loc.GetString("rmc-fusion-reactor-remove-finish-self", ("cell", cell), ("reactor", ent));
        _popup.PopupClient(msg, ent, user);

        UpdateAppearance(ent);
    }

    private void OnFusionReactorRepairWeldingDoAfter(Entity<RMCFusionReactorComponent> ent, ref RMCFusionReactorRepairDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        if (ent.Comp.State != args.State)
            return;

        SetFusionReactorOverloaded(ent, false, args.User);

        ent.Comp.State = args.State switch
        {
            RMCFusionReactorState.Wrench => RMCFusionReactorState.Working,
            RMCFusionReactorState.Wire => RMCFusionReactorState.Wrench,
            RMCFusionReactorState.Weld => RMCFusionReactorState.Wire,
            _ => throw new ArgumentOutOfRangeException(),
        };
        ent.Comp.TerminalFailure = false;

        Dirty(ent);
        UpdateAppearance(ent);
        ReactorUpdated(ent);
    }

    private void OnFusionReactorInteractHand(Entity<RMCFusionReactorComponent> ent, ref InteractHandEvent args)
    {
        var user = args.User;
        if (!HasComp<XenoComponent>(user))
        {
            args.Handled = true;
            if (ent.Comp.Overloaded)
            {
                _popup.PopupClient(Loc.GetString("rmc-fusion-reactor-overload-shutdown-blocked", ("reactor", ent)),
                    ent,
                    user,
                    SmallCaution);
                return;
            }

            if (ent.Comp.Enabled)
            {
                var shutdown = new RMCFusionReactorShutdownDoAfterEvent();
                var shutdownDoAfter = new DoAfterArgs(EntityManager, user, ent.Comp.ToggleDelay, shutdown, ent)
                {
                    BreakOnMove = true,
                    DuplicateCondition = DuplicateConditions.SameEvent,
                };
                if (_doAfter.TryStartDoAfter(shutdownDoAfter))
                {
                    _popup.PopupClient(Loc.GetString("rmc-fusion-reactor-shutting-down", ("reactor", ent)),
                        ent,
                        user);
                }

                return;
            }

            if (ent.Comp.TerminalFailure)
            {
                _popup.PopupClient(Loc.GetString("rmc-fusion-reactor-terminal-failure", ("reactor", ent)),
                    ent,
                    user,
                    SmallCaution);
                return;
            }

            if (ent.Comp.State == RMCFusionReactorState.Working && HasUsableFusionReactorCell(ent))
            {
                var start = new RMCFusionReactorToggleDoAfterEvent();
                var startDoAfter = new DoAfterArgs(EntityManager, user, ent.Comp.ToggleDelay, start, ent)
                {
                    BreakOnMove = true,
                    DuplicateCondition = DuplicateConditions.SameEvent,
                };
                if (_doAfter.TryStartDoAfter(startDoAfter))
                {
                    _popup.PopupClient(Loc.GetString("rmc-fusion-reactor-starting", ("reactor", ent)),
                        ent,
                        user);
                }

                return;
            }

            var toggle = new RMCFusionReactorToggleDoAfterEvent();
            var toggleDoAfter = new DoAfterArgs(EntityManager, user, ent.Comp.EmergencyStartDelay, toggle, ent)
            {
                BreakOnMove = true,
                DuplicateCondition = DuplicateConditions.SameEvent,
            };
            if (_doAfter.TryStartDoAfter(toggleDoAfter))
            {
                _popup.PopupClient(Loc.GetString("rmc-fusion-reactor-emergency-start", ("reactor", ent)),
                    ent,
                    user,
                    SmallCaution);
            }

            return;
        }

        if (!HasComp<MeleeWeaponComponent>(user))
            return;

        if (HasActiveFusionReactorDoAfter(user))
            return;

        if (ent.Comp.Overloaded)
        {
            args.Handled = true;
            var stopOverloadEv = new RMCFusionReactorStopOverloadDoAfterEvent();
            var stopOverloadDoAfter = new DoAfterArgs(EntityManager, user, ent.Comp.XenoOverloadStopDelay, stopOverloadEv, ent, ent)
            {
                BreakOnMove = true,
                DuplicateCondition = DuplicateConditions.SameEvent,
            };

            _doAfter.TryStartDoAfter(stopOverloadDoAfter);
            return;
        }

        if (ent.Comp.State == RMCFusionReactorState.Weld)
        {
            _popup.PopupClient(Loc.GetString("rmc-fusion-reactor-already-destroyed", ("reactor", ent)), ent, user);
            return;
        }

        var ev = new RMCFusionReactorDestroyDoAfterEvent();
        var doAfter = new DoAfterArgs(EntityManager, user, ent.Comp.DestroyDelay, ev, ent, ent)
        {
            BreakOnMove = true,
            DuplicateCondition = DuplicateConditions.SameEvent,
        };

        _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnFusionReactorToggleDoAfter(
        Entity<RMCFusionReactorComponent> ent,
        ref RMCFusionReactorToggleDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.Enabled || ent.Comp.TerminalFailure)
            return;

        args.Handled = true;
        SetFusionReactorEnabled(ent, true);
        _popup.PopupClient(Loc.GetString("rmc-fusion-reactor-started", ("reactor", ent)), ent, args.User);
    }

    private void OnFusionReactorShutdownDoAfter(
        Entity<RMCFusionReactorComponent> ent,
        ref RMCFusionReactorShutdownDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !ent.Comp.Enabled || ent.Comp.Overloaded)
            return;

        args.Handled = true;
        SetFusionReactorEnabled(ent, false);
        _popup.PopupClient(Loc.GetString("rmc-fusion-reactor-shut-down", ("reactor", ent)), ent, args.User);
    }

    public void SetFusionReactorEnabled(
        Entity<RMCFusionReactorComponent> reactor,
        bool enabled,
        float startingOutputPercent = 0)
    {
        if (enabled && reactor.Comp.TerminalFailure)
            return;

        reactor.Comp.Enabled = enabled;
        reactor.Comp.OutputPercent = enabled ? Math.Clamp(startingOutputPercent, 0, 100) : 0;
        reactor.Comp.CurrentOutput = enabled ? reactor.Comp.Watts * reactor.Comp.OutputPercent / 100 : 0;
        reactor.Comp.NextRampAt = TimeSpan.Zero;
        reactor.Comp.NextFuelUseAt = TimeSpan.Zero;
        reactor.Comp.NextFailureCheckAt = TimeSpan.Zero;
        if (!enabled)
            SetFusionReactorOverloaded(reactor, false);
        Dirty(reactor);
        UpdateAppearance((reactor.Owner, reactor.Comp));
        ReactorUpdated((reactor.Owner, reactor.Comp));
    }

    private void OnFusionReactorStopOverloadDoAfter(Entity<RMCFusionReactorComponent> ent, ref RMCFusionReactorStopOverloadDoAfterEvent args)
    {
        var user = args.User;
        if (args.Cancelled || args.Handled)
            return;

        if (!ent.Comp.Overloaded || !HasComp<XenoComponent>(user) || !HasComp<MeleeWeaponComponent>(user))
            return;

        args.Handled = true;
        SetFusionReactorOverloaded(ent, false, user);
        _popup.PopupPredicted(
            Loc.GetString("rmc-fusion-reactor-overload-stop-xeno", ("reactor", ent)),
            Loc.GetString("rmc-fusion-reactor-overload-stop-xeno-others", ("xeno", user), ("reactor", ent)),
            ent,
            user,
            MediumCaution);
        _audio.PlayPredicted(ent.Comp.OverloadStopSound, ent, user);
    }

    private void OnFusionReactorDestroyDoAfter(Entity<RMCFusionReactorComponent> ent, ref RMCFusionReactorDestroyDoAfterEvent args)
    {
        var user = args.User;
        if (args.Cancelled || args.Handled)
            return;

        if (ent.Comp.State == RMCFusionReactorState.Weld)
        {
            _popup.PopupClient(Loc.GetString("rmc-fusion-reactor-already-destroyed", ("reactor", ent)), ent, user);
            return;
        }

        args.Handled = true;
        DestroyReactor(ent, args.User);

        if (ent.Comp.State != RMCFusionReactorState.Weld)
            args.Repeat = true;
    }

    public void DestroyReactor(Entity<RMCFusionReactorComponent> ent, EntityUid? user)
    {
        SetFusionReactorOverloaded(ent, false, user);

        ent.Comp.State = ent.Comp.State switch
        {
            RMCFusionReactorState.Working => RMCFusionReactorState.Wrench,
            RMCFusionReactorState.Wrench => RMCFusionReactorState.Wire,
            RMCFusionReactorState.Wire => RMCFusionReactorState.Weld,
            _ => throw new ArgumentOutOfRangeException(),
        };

        if (ent.Comp.State == RMCFusionReactorState.Weld)
        {
            ent.Comp.TerminalFailure = true;
            ent.Comp.Enabled = false;
            ent.Comp.OutputPercent = 0;
            ent.Comp.CurrentOutput = 0;
        }

        Dirty(ent);
        UpdateAppearance(ent);

        _popup.PopupClient(Loc.GetString("rmc-fusion-reactor-destroyed", ("reactor", ent)), ent, user, SmallCaution);

        ReactorUpdated(ent);
    }

    public void FullyDestroy(Entity<RMCFusionReactorComponent> ent)
    {
        SetFusionReactorOverloaded(ent, false);

        ent.Comp.State = RMCFusionReactorState.Weld;
        ent.Comp.TerminalFailure = true;
        ent.Comp.Enabled = false;
        ent.Comp.OutputPercent = 0;
        ent.Comp.CurrentOutput = 0;
        Dirty(ent);
        UpdateAppearance(ent);
    }

    private void OnFusionReactorExamined(Entity<RMCFusionReactorComponent> ent, ref ExaminedEvent args)
    {
        if (HasComp<XenoComponent>(args.Examiner))
            return;

        using (args.PushGroup(nameof(RMCFusionReactorComponent)))
        {
            if (ent.Comp.State != RMCFusionReactorState.Working)
            {
                var msg = ent.Comp.State switch
                {
                    RMCFusionReactorState.Wrench => "rmc-fusion-reactor-examine-repair-wrench",
                    RMCFusionReactorState.Wire => "rmc-fusion-reactor-examine-repair-wirecutters",
                    RMCFusionReactorState.Weld => "rmc-fusion-reactor-examine-repair-welder",
                    _ => throw new ArgumentOutOfRangeException(),
                };

                args.PushMarkup(Loc.GetString(msg));
            }

            if (!_container.TryGetContainer(ent, ent.Comp.CellContainerSlot, out var container) ||
                container.ContainedEntities.Count == 0)
            {
                args.PushMarkup(Loc.GetString("rmc-fusion-reactor-examine-needs-cell"));
            }
            else if (container.ContainedEntities.TryFirstOrNull(out var cell) &&
                     TryComp(cell.Value, out RMCFusionCellComponent? fusionCell))
            {
                args.PushMarkup(Loc.GetString("rmc-fusion-reactor-examine-fuel",
                    ("fuel", MathF.Round(fusionCell.Fuel)),
                    ("maxFuel", MathF.Round(fusionCell.MaxFuel))));
            }

            args.PushMarkup(Loc.GetString(ent.Comp.Enabled
                    ? "rmc-fusion-reactor-examine-enabled"
                    : "rmc-fusion-reactor-examine-disabled",
                ("output", MathF.Round(ent.Comp.CurrentOutput)),
                ("percent", MathF.Round(ent.Comp.OutputPercent))));

            var overload = new RMCFusionReactorOverloadStatusEvent(ent, args.Examiner);
            RaiseLocalEvent(ent.Owner, ref overload, true);
            if (overload.Text != null)
                args.PushMarkup(overload.Text);
            else if (ent.Comp.Overloaded)
                args.PushMarkup(Loc.GetString("rmc-fusion-reactor-overload-examine"));
        }
    }

    private void OnReactorPoweredLightMapInit(Entity<RMCReactorPoweredLightComponent> ent, ref MapInitEvent args)
    {
        TrackReactorPoweredLight(ent);
    }

    private void OnReactorPoweredLightMoved(Entity<RMCReactorPoweredLightComponent> ent, ref EntParentChangedMessage args)
    {
        TrackReactorPoweredLight(ent);
    }

    private void OnReactorPoweredLightRemoved<T>(Entity<RMCReactorPoweredLightComponent> ent, ref T args)
    {
        RemoveTrackedEntity(_reactorPoweredLights, ent);
    }

    private void TrackReactor(Entity<RMCFusionReactorComponent> ent)
    {
        RemoveTrackedEntity(_reactorsByMap, ent);
        if (!TryComp(ent, out TransformComponent? xform))
            return;

        _reactorsByMap.GetOrNew(xform.MapID).Add(ent);
        _reactorsUpdated.Add(xform.MapID);
    }

    private void TrackReactorPoweredLight(Entity<RMCReactorPoweredLightComponent> ent)
    {
        RemoveTrackedEntity(_reactorPoweredLights, ent);
        if (!TryComp(ent, out TransformComponent? xform))
            return;

        _reactorPoweredLights.GetOrNew(xform.MapID).Add(ent);
        _reactorsUpdated.Add(xform.MapID);
    }

    private void RemoveTrackedEntity(Dictionary<MapId, HashSet<EntityUid>> registry, EntityUid uid)
    {
        foreach (var (map, entities) in registry)
        {
            if (entities.Remove(uid))
                _reactorsUpdated.Add(map);
        }
    }

    private void OnApcSetChannelBuiMsg(Entity<RMCApcComponent> ent, ref RMCApcSetChannelBuiMsg args)
    {
        var channel = (int) args.Channel;
        if (ent.Comp.Locked ||
            !CanApcOpenUi(ent) ||
            !_skills.HasSkill(args.Actor, ent.Comp.Skill, ent.Comp.SkillLevel) ||
            args.Channel < 0 ||
            channel >= ent.Comp.Channels.Length ||
            !Enum.IsDefined(args.State))
        {
            return;
        }

        ent.Comp.Channels[channel].Button = args.State;
        Dirty(ent);
        ToUpdate.Add(ent);
    }

    private void OnApcCover(Entity<RMCApcComponent> ent, ref RMCApcCoverBuiMsg args)
    {
        if (!CanApcOpenUi(ent) ||
            !_skills.HasSkill(args.Actor, ent.Comp.Skill, ent.Comp.SkillLevel) ||
            ent.Comp.Locked)
        {
            return;
        }

        ent.Comp.CoverLockedButton = !ent.Comp.CoverLockedButton;
        Dirty(ent);
    }

    private void OnApcMainBreaker(Entity<RMCApcComponent> ent, ref RMCApcMainBreakerBuiMsg args)
    {
        if (!CanApcOpenUi(ent) ||
            !_skills.HasSkill(args.Actor, ent.Comp.Skill, ent.Comp.SkillLevel) ||
            ent.Comp.Locked)
        {
            return;
        }

        ent.Comp.MainBreakerButton = !ent.Comp.MainBreakerButton;
        Dirty(ent);
        UpdateApcAppearance(ent);
        ToUpdate.Add(ent);
    }

    private void OnApcChargeMode(Entity<RMCApcComponent> ent, ref RMCApcChargeModeBuiMsg args)
    {
        if (!CanApcOpenUi(ent) ||
            !_skills.HasSkill(args.Actor, ent.Comp.Skill, ent.Comp.SkillLevel) ||
            ent.Comp.Locked)
        {
            return;
        }

        ent.Comp.ChargeModeButton = !ent.Comp.ChargeModeButton;
        Dirty(ent);
        ToUpdate.Add(ent);
    }

    protected void UpdateAppearance(Entity<RMCFusionReactorComponent> ent)
    {
        switch (ent.Comp.State)
        {
            case RMCFusionReactorState.Weld:
                _appearance.SetData(ent, RMCFusionReactorLayers.Layer, RMCFusionReactorVisuals.Weld);
                return;
            case RMCFusionReactorState.Wire:
                _appearance.SetData(ent, RMCFusionReactorLayers.Layer, RMCFusionReactorVisuals.Wire);
                return;
            case RMCFusionReactorState.Wrench:
                _appearance.SetData(ent, RMCFusionReactorLayers.Layer, RMCFusionReactorVisuals.Wrench);
                return;
        }

        if (!ent.Comp.Enabled)
        {
            _appearance.SetData(ent, RMCFusionReactorLayers.Layer, RMCFusionReactorVisuals.Off);
            return;
        }

        if (!_container.TryGetContainer(ent, ent.Comp.CellContainerSlot, out var container) ||
            !container.ContainedEntities.TryFirstOrNull(out var cell) ||
            !TryComp(cell.Value, out RMCFusionCellComponent? fusionCell) ||
            fusionCell.Fuel <= 0)
        {
            _appearance.SetData(ent, RMCFusionReactorLayers.Layer, RMCFusionReactorVisuals.Empty);
            return;
        }

        if (ent.Comp.Overloaded)
        {
            _appearance.SetData(ent, RMCFusionReactorLayers.Layer, RMCFusionReactorVisuals.Overloaded);
            return;
        }

        var visual = ent.Comp.OutputPercent switch
        {
            >= 100 => RMCFusionReactorVisuals.Hundred,
            >= 75 => RMCFusionReactorVisuals.SeventyFive,
            >= 50 => RMCFusionReactorVisuals.Fifty,
            >= 25 => RMCFusionReactorVisuals.TwentyFive,
            _ => RMCFusionReactorVisuals.Ten,
        };
        _appearance.SetData(ent, RMCFusionReactorLayers.Layer, visual);
    }

    private void TryStartFusionReactorOverload(Entity<RMCFusionReactorComponent> ent, EntityUid user, EntityUid used)
    {
        if (_net.IsClient)
            return;

        if (HasActiveFusionReactorDoAfter(user))
            return;

        if (!CanToggleFusionReactorOverload(ent, user, used))
            return;

        var ev = new RMCFusionReactorOverloadDoAfterEvent();
        var delay = ent.Comp.OverloadDelay * _skills.GetSkillDelayMultiplier(user, ent.Comp.OverloadSkill);
        var doAfter = new DoAfterArgs(EntityManager, user, delay, ev, ent, used: used)
        {
            BreakOnMove = true,
            BreakOnHandChange = true,
            DuplicateCondition = DuplicateConditions.SameEvent,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        var msg = Loc.GetString(ent.Comp.Overloaded
                ? "rmc-fusion-reactor-overload-start-disable"
                : "rmc-fusion-reactor-overload-start-enable",
            ("reactor", ent));
        _popup.PopupClient(msg, ent, user);
    }

    private void OnFusionReactorOverloadDoAfter(Entity<RMCFusionReactorComponent> ent, ref RMCFusionReactorOverloadDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used)
            return;

        args.Handled = true;

        if (!CanToggleFusionReactorOverload(ent, args.User, used))
            return;

        var overloaded = !ent.Comp.Overloaded;
        SetFusionReactorOverloaded(ent, overloaded, args.User);

        var msg = Loc.GetString(overloaded
                ? "rmc-fusion-reactor-overload-enabled"
                : "rmc-fusion-reactor-overload-disabled",
            ("reactor", ent));
        _popup.PopupClient(msg, ent, args.User);
    }

    private bool CanToggleFusionReactorOverload(Entity<RMCFusionReactorComponent> ent, EntityUid user, EntityUid used)
    {
        if (!_tool.HasQuality(used, ent.Comp.OverloadQuality))
            return false;

        if (!_skills.HasSkill(user, ent.Comp.OverloadSkill, ent.Comp.OverloadSkillLevel))
            return false;

        if (ent.Comp.State != RMCFusionReactorState.Working ||
            !ent.Comp.Enabled ||
            ent.Comp.CurrentOutput <= 0)
            return false;

        if (!HasFusionReactorCell(ent))
            return false;

        var ev = new RMCFusionReactorCanOverloadEvent(ent, user);
        RaiseLocalEvent(ent.Owner, ref ev, true);
        if (!ev.CanOverload)
            return false;

        return true;
    }

    private bool HasFusionReactorCell(Entity<RMCFusionReactorComponent> ent)
    {
        return _container.TryGetContainer(ent, ent.Comp.CellContainerSlot, out var container) &&
               container.ContainedEntities.Count > 0;
    }

    private bool HasUsableFusionReactorCell(Entity<RMCFusionReactorComponent> ent)
    {
        return _container.TryGetContainer(ent, ent.Comp.CellContainerSlot, out var container) &&
               container.ContainedEntities.TryFirstOrNull(out var cell) &&
               TryComp(cell.Value, out RMCFusionCellComponent? fusionCell) &&
               fusionCell.Fuel > 0;
    }

    private bool HasActiveFusionReactorDoAfter(EntityUid user)
    {
        if (!TryComp<DoAfterComponent>(user, out var doAfter))
            return false;

        foreach (var active in doAfter.DoAfters.Values)
        {
            if (active.Cancelled || active.Completed)
                continue;

            if (active.Args.Target is { } target &&
                HasComp<RMCFusionReactorComponent>(target))
            {
                return true;
            }

            if (active.Args.EventTarget is { } eventTarget &&
                HasComp<RMCFusionReactorComponent>(eventTarget))
            {
                return true;
            }
        }

        return false;
    }

    public void SetFusionReactorOverloaded(Entity<RMCFusionReactorComponent> ent, bool overloaded, EntityUid? user = null)
    {
        if (ent.Comp.Overloaded == overloaded)
            return;

        ent.Comp.Overloaded = overloaded;
        ent.Comp.OverloadNextFeedbackAt = TimeSpan.Zero;
        Dirty(ent);
        UpdateAppearance(ent);
        ReactorUpdated(ent);

        var ev = new RMCFusionReactorOverloadChangedEvent(ent, overloaded);
        RaiseLocalEvent(ent.Owner, ref ev, true);
    }

    private void TryRepair(
        Entity<RMCFusionReactorComponent> ent,
        EntityUid user,
        EntityUid used,
        RMCFusionReactorState state)
    {
        string msg;
        if (ent.Comp.State == RMCFusionReactorState.Working)
        {
            msg = Loc.GetString("rmc-fusion-reactor-repair-not-needed", ("reactor", ent));
            _popup.PopupClient(msg, ent, user, SmallCaution);
            return;
        }
        else if (ent.Comp.State != state)
        {
            msg = Loc.GetString("rmc-fusion-reactor-repair-different-tool", ("reactor", ent));
            _popup.PopupClient(msg, ent, user, SmallCaution);
            return;
        }

        var quality = state switch
        {
            RMCFusionReactorState.Wrench => ent.Comp.WrenchQuality,
            RMCFusionReactorState.Wire => ent.Comp.CuttingQuality,
            RMCFusionReactorState.Weld => ent.Comp.WeldingQuality,
            _ => throw new ArgumentOutOfRangeException(nameof(state), state, null),
        };

        var toolUsed = _tool.UseTool(
            used,
            user,
            ent,
            (float)ent.Comp.RepairDelay.TotalSeconds,
            quality,
            new RMCFusionReactorRepairDoAfterEvent(state),
            ent.Comp.WeldingCost,
            duplicateCondition: DuplicateConditions.SameTool
        );

        if (!toolUsed)
            return;

        msg = Loc.GetString("rmc-fusion-reactor-repair-start-self", ("reactor", ent), ("tool", used));
        _popup.PopupClient(msg, ent, user);
    }

    protected bool TryGetPowerArea(EntityUid ent, out Entity<RMCAreaPowerComponent> areaPower)
    {
        areaPower = default;
        if (!_area.TryGetArea(ent, out var area, out _))
            return false;

        var areaPowerComp = EnsureComp<RMCAreaPowerComponent>(area.Value);
        areaPower = (area.Value, areaPowerComp);
        return true;
    }

    public bool HasApcInArea(EntityUid areaUid)
    {
        var query = EntityQueryEnumerator<RMCApcComponent>();
        while (query.MoveNext(out var uid, out var apc))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            // Use the entity's current area instead of the delayed registry field. This both
            // closes the same-tick construction race and avoids a moved APC blocking its old area.
            if (_area.TryGetArea(uid, out var area, out _) && area.Value.Owner == areaUid)
                return true;
        }

        return false;
    }

    private float GetNewPowerLoad(Entity<RMCPowerReceiverComponent> receiver)
    {
        SharedApcPowerReceiverComponent? apcReceiver = null;
        if (_powerReceiver.ResolveApc(receiver.Owner, ref apcReceiver) && !apcReceiver.NeedsPower)
            return 0;

        return receiver.Comp.RequestedMode switch
        {
            RMCPowerMode.Off => 0,
            RMCPowerMode.Idle => receiver.Comp.IdleLoad,
            RMCPowerMode.Active => receiver.Comp.IdleLoad + receiver.Comp.ActiveLoad,
            _ => throw new ArgumentOutOfRangeException(),
        };
    }

    /// <summary>
    /// Sets the load mode a receiver requests while powered.
    /// </summary>
    public void SetReceiverMode(Entity<RMCPowerReceiverComponent?> receiver, RMCPowerMode mode)
    {
        SetPowerMode(receiver, mode == RMCPowerMode.Off ? RMCPowerMode.Idle : mode);
    }

    /// <summary>
    /// Queues a one-off energy draw for the next power update.
    /// </summary>
    public bool TryUseOneOffPower(EntityUid receiver, int amount)
    {
        return !_net.IsClient && TryGetPowerArea(receiver, out _) && AddOneOffEnergy(receiver, amount);
    }

    protected HashSet<EntityUid> GetAreaReceivers(Entity<RMCAreaPowerComponent> area, RMCPowerChannel channel)
    {
        return channel switch
        {
            RMCPowerChannel.Equipment => area.Comp.EquipmentReceivers,
            RMCPowerChannel.Lighting => area.Comp.LightingReceivers,
            RMCPowerChannel.Environment => area.Comp.EnvironmentReceivers,
            _ => throw new ArgumentOutOfRangeException(nameof(channel), channel, null),
        };
    }

    protected void UpdateApcChannel(
        Entity<RMCApcComponent> apc,
        Entity<RMCAreaPowerComponent> area,
        RMCPowerChannel channel,
        bool on,
        bool notify = true)
    {
        ref var apcChannel = ref apc.Comp.Channels[(int) channel];
        var desired = apcChannel.Button == RMCApcButtonState.Off
            ? false
            : on;

        if (apcChannel.On == desired)
        {
            UpdateApcChannelVisual(apc, channel);
            return;
        }

        apcChannel.On = desired;
        UpdateApcChannelVisual(apc, channel);

        if (notify)
            PowerUpdated(area, channel, desired);
    }

    protected virtual void PowerUpdated(Entity<RMCAreaPowerComponent> area, RMCPowerChannel channel, bool on)
    {
    }

    public bool IsAreaPowered(Entity<RMCAreaPowerComponent?> area, RMCPowerChannel channel)
    {
        if (!_areaPowerQuery.Resolve(area, ref area.Comp, false))
            return false;

        if (_areaQuery.TryComp(area, out var areaComponent) && areaComponent.AlwaysPowered)
            return true;

        foreach (var apcId in area.Comp.Apcs)
        {
            if (!_apcQuery.TryComp(apcId, out var apc))
                continue;

            if (apc.Channels[(int)channel].On)
                return true;
        }

        return false;
    }

    public abstract bool IsPowered(EntityUid ent);

    private bool AnyReactorsOn(MapId map)
    {
        if (!_reactorsByMap.TryGetValue(map, out var reactors))
            return false;

        reactors.RemoveWhere(uid =>
            !HasComp<RMCFusionReactorComponent>(uid) ||
            !TryComp(uid, out TransformComponent? xform) ||
            xform.MapID != map);

        foreach (var uid in reactors)
        {
            if (TryComp(uid, out RMCFusionReactorComponent? reactor) &&
                reactor.Enabled &&
                reactor.CurrentOutput > 0)
            {
                return true;
            }
        }

        return false;
    }

    protected void ReactorUpdated(Entity<RMCFusionReactorComponent> ent)
    {
        var mapId = _transform.GetMapId(ent.Owner);
        _reactorsUpdated.Add(mapId);
    }

    protected void UpdateReceiverPower(EntityUid receiver, ref PowerChangedEvent ev)
    {
        SharedApcPowerReceiverComponent? receiverComp = null;
        if (!_powerReceiver.ResolveApc(receiver, ref receiverComp))
            return;

        if (receiverComp.Powered == ev.Powered)
            return;

        if (!receiverComp.NeedsPower)
            return;

        receiverComp.Powered = ev.Powered;
        Dirty(receiver, receiverComp);

        RaiseLocalEvent(receiver, ref ev);

        if (_appearanceQuery.TryComp(receiver, out var appearance))
            _appearance.SetData(receiver, PowerDeviceVisuals.Powered, ev.Powered, appearance);
    }

    public virtual void RecalculatePower()
    {
        _recalculate = true;
    }

    private void OffsetApcVisual(EntityUid uid)
    {
        var sprite = EnsureComp<SpriteSetRenderOrderComponent>(uid);
        switch (Transform(uid).LocalRotation.GetDir())
        {
            case Direction.South:
                _sprite.SetOffset(uid, new Vector2(0.45f, -0.32f));
                break;
            case Direction.East:
                _sprite.SetOffset(uid, new Vector2(0.7f, -1.45f));
                break;
            case Direction.North:
                _sprite.SetOffset(uid, new Vector2(-0.5f, -1.5f));
                break;
            case Direction.West:
                _sprite.SetOffset(uid, new Vector2(-0.7f, -0.4f));
                break;
        }

        Dirty(uid, sprite);
    }

    private void UpdateConstructionApcVisual(EntityUid uid)
    {
        MoveConstructionApcOffWallTile(uid);
        OffsetApcVisual(uid);
    }

    private void MoveConstructionApcOffWallTile(EntityUid uid)
    {
        if (!TryComp(uid, out TransformComponent? xform))
            return;

        if (!HasWallAtCoordinates(xform.Coordinates))
            return;

        var direction = xform.LocalRotation.GetDir();
        if (direction == Direction.Invalid)
            return;

        var coordinates = xform.Coordinates.Offset(direction.ToVec());
        _transform.SetCoordinates((uid, xform, MetaData(uid)), coordinates, xform.LocalRotation);
        _transform.AnchorEntity((uid, xform));
    }

    private bool HasWallAtCoordinates(EntityCoordinates coordinates)
    {
        _wallLookup.Clear();
        _lookup.GetEntitiesInRange(coordinates, 0.2f, _wallLookup, LookupFlags.Static);
        foreach (var wall in _wallLookup)
        {
            if (_tags.HasTag(wall, WallTag))
                return true;
        }

        return false;
    }

    private void OnApcFrameInteractUsing(Entity<RMCApcFrameComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || EntityManager.IsQueuedForDeletion(ent) || !_tool.HasQuality(args.Used, ent.Comp.WrenchTool))
            return;

        args.Handled = true;
        if (_net.IsServer)
        {
            SpawnNextToOrDrop(ent.Comp.MetalPrototype, ent);
            QueueDel(ent);
        }
    }

    private void OnApcFrameAfterInteract(Entity<RMCApcFrameComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled ||
            !args.CanReach ||
            EntityManager.IsQueuedForDeletion(ent) ||
            !_hands.IsHolding(args.User, ent.Owner) ||
            args.Target is not { } target ||
            TerminatingOrDeleted(target) ||
            !_tags.HasTag(target, WallTag))
        {
            return;
        }

        var wallCoords = _transform.GetMoverCoordinates(target);
        if (_transform.GetGrid(wallCoords) is not { } gridId ||
            Transform(args.User).GridUid != gridId ||
            !TryComp(gridId, out MapGridComponent? grid))
        {
            return;
        }

        var wallIndices = _map.TileIndicesFor(gridId, grid, wallCoords);
        var userIndices = _map.WorldToTile(gridId, grid, _transform.GetWorldPosition(args.User));
        var delta = wallIndices - userIndices;
        if (Math.Abs(delta.X) + Math.Abs(delta.Y) != 1)
            return;

        var placeCoords = _map.GridTileToLocal(gridId, grid, userIndices);
        if (HasWallAtCoordinates(placeCoords) ||
            !_map.TryGetTileRef(gridId, grid, userIndices, out var tile) ||
            tile.Tile.IsEmpty)
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-frame-invalid-spot"), args.User, args.User, SmallCaution);
            args.Handled = true;
            return;
        }

        if (!_area.TryGetArea(placeCoords, out var area, out _) ||
            area.Value.Comp.AlwaysPowered)
        {
            _popup.PopupClient(Loc.GetString("rmc-apc-frame-invalid-area"), args.User, args.User, SmallCaution);
            args.Handled = true;
            return;
        }

        if (HasApcInArea(area.Value))
        {
            if (_net.IsServer)
                _popup.PopupEntity(Loc.GetString("rmc-apc-construction-area-occupied"), args.User, args.User, SmallCaution);
            args.Handled = true;
            return;
        }

        args.Handled = true;
        if (_net.IsClient)
            return;

        var apcDir = Angle.FromWorldVec(delta).GetCardinalDir();
        var apc = Spawn(ent.Comp.BuildingPrototype, placeCoords);
        _transform.SetLocalRotation(apc, apcDir.ToAngle());
        if (!Transform(apc).Anchored)
        {
            QueueDel(apc);
            return;
        }
        OffsetApcVisual(apc);
        QueueDel(ent);
    }

    public override void Update(float frameTime)
    {
        if (_recalculate)
        {
            _recalculate = false;
            var areaPowerQuery = EntityQueryEnumerator<RMCAreaPowerComponent>();
            while (areaPowerQuery.MoveNext(out _, out var areaPower))
            {
                areaPower.Apcs.Clear();
                areaPower.EquipmentReceivers.Clear();
                areaPower.LightingReceivers.Clear();
                areaPower.EnvironmentReceivers.Clear();
                Array.Clear(areaPower.Load);
            }

            var apcQuery = EntityQueryEnumerator<RMCApcComponent>();
            while (apcQuery.MoveNext(out var uid, out _))
            {
                ToUpdate.Add(uid);
            }

            var receiverQuery = EntityQueryEnumerator<RMCPowerReceiverComponent>();
            while (receiverQuery.MoveNext(out var uid, out _))
            {
                ToUpdate.Add(uid);
            }

            var reactorQuery = EntityQueryEnumerator<RMCFusionReactorComponent>();
            _reactorsByMap.Clear();
            while (reactorQuery.MoveNext(out var uid, out _))
            {
                var map = Transform(uid).MapID;
                _reactorsByMap.GetOrNew(map).Add(uid);
                _reactorsUpdated.Add(map);
            }

            _reactorPoweredLights.Clear();
            var lightQuery = EntityQueryEnumerator<RMCReactorPoweredLightComponent>();
            while (lightQuery.MoveNext(out var uid, out _))
            {
                var map = Transform(uid).MapID;
                _reactorPoweredLights.GetOrNew(map).Add(uid);
                _reactorsUpdated.Add(map);
            }
        }

        if (_net.IsClient)
        {
            ToUpdate.Clear();
            _reactorsUpdated.Clear();
            return;
        }

        try
        {
            foreach (var map in _reactorsUpdated)
            {
                var powered = AnyReactorsOn(map);
                if (!_reactorPoweredLights.TryGetValue(map, out var lights))
                    continue;

                lights.RemoveWhere(uid =>
                    !HasComp<RMCReactorPoweredLightComponent>(uid) ||
                    !TryComp(uid, out TransformComponent? xform) ||
                    xform.MapID != map);

                foreach (var uid in lights)
                {
                    var poweredLight = Comp<RMCReactorPoweredLightComponent>(uid);
                    poweredLight.Enabled = powered;
                    Dirty(uid, poweredLight);
                    _appearance.SetData(uid, ToggleableVisuals.Enabled, powered);
                    Pointlight.SetEnabled(uid, powered);
                }
            }
        }
        finally
        {
            _reactorsUpdated.Clear();
        }

        try
        {
            foreach (var update in ToUpdate)
            {
                if (TerminatingOrDeleted(update))
                    continue;

                if (_apcQuery.TryComp(update, out var apc))
                {
                    if (_areaPowerQuery.TryComp(apc.Area, out var oldArea))
                    {
                        oldArea.Apcs.Remove(update);
                        Dirty(apc.Area.Value, oldArea);
                        RefreshAreaPower((apc.Area.Value, oldArea));
                    }
                }

                if (_powerReceiverQuery.TryComp(update, out var receiver))
                {
                    if (_areaPowerQuery.TryComp(receiver.Area, out var oldArea))
                    {
                        if (GetAreaReceivers((receiver.Area.Value, oldArea), receiver.Channel).Remove(update))
                            oldArea.Load[(int) receiver.Channel] = Math.Max(0,
                                oldArea.Load[(int) receiver.Channel] - receiver.LastLoad);
                        Dirty(receiver.Area.Value, oldArea);
                    }
                }

                if (!TryGetPowerArea(update, out var area))
                {
                    if (apc != null)
                    {
                        apc.Area = null;
                        apc.ExternalPower = false;
                        apc.RequestedPower = 0;
                        apc.DeliveredPower = 0;
                        Dirty(update, apc);
                    }

                    if (receiver != null)
                    {
                        receiver.Area = null;
                        receiver.LastLoad = 0;
                        receiver.PendingOneOffEnergy = 0;
                        Dirty(update, receiver);

                        var unpowered = new PowerChangedEvent(false, 0);
                        UpdateReceiverPower(update, ref unpowered);
                    }

                    continue;
                }

                if (apc != null)
                {
                    if (area.Comp.Apcs.Add(update))
                        Dirty(area);

                    apc.Area = area;
                    Dirty(update, apc);
                }

                if (receiver != null)
                {
                    receiver.Area = area;
                    Dirty(update, receiver);

                    var ev = new PowerChangedEvent(IsAreaPowered((area, area), receiver.Channel), 0);
                    UpdateReceiverPower(update, ref ev);

                    if (GetAreaReceivers(area, receiver.Channel).Add(update))
                    {
                        receiver.LastLoad = _areaQuery.TryComp(area, out var areaComponent) && areaComponent.AlwaysPowered
                            ? 0
                            : GetNewPowerLoad((update, receiver));
                        area.Comp.Load[(int) receiver.Channel] += receiver.LastLoad;
                        Dirty(area);
                    }
                }
            }
        }
        finally
        {
            ToUpdate.Clear();
        }
    }
}
