using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.AntiAir;
using Content.Shared._RMC14.Announce;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.ARES;
using Content.Shared._RMC14.ARES.Logs;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Chat;
using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.Marines.Roles.Ranks;
using Content.Shared._RMC14.Marines.Skills.Pamphlets;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared._RMC14.OrbitalCannon;
using Content.Shared._RMC14.Roles;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Scoping;
using Content.Shared._RMC14.SupplyDrop;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared._RMC14.Vendors;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Administration.Logs;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Events;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.Overwatch;

public abstract class SharedOverwatchConsoleSystem : EntitySystem
{
    private const string AdministratorGroup = "ADMINISTRATOR";

    [Dependency] protected readonly ISharedPlayerManager Player = default!;
    [Dependency] protected readonly SharedTransformSystem TransformSystem = default!;

    [Dependency] private readonly ISharedAdminLogManager _adminLog = default!;
    [Dependency] private readonly RMCShipAntiAirSystem _antiAir = default!;
    [Dependency] private readonly AreaSystem _area = default!;
    [Dependency] private readonly IConfigurationManager _config = default!;
    [Dependency] private readonly ARESCoreSystem _core = default!;
    [Dependency] private readonly DialogSystem _dialog = default!;
    [Dependency] private readonly SharedEyeSystem _eye = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly SharedMarineAnnounceSystem _marineAnnounce = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly OrbitalCannonSystem _orbitalCannon = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SharedRMCChatSystem _rmcChat = default!;
    [Dependency] private readonly SharedRMCOverwatchTripodCameraSystem _tripod = default!;
    [Dependency] private readonly SquadSystem _squad = default!;
    [Dependency] private readonly SharedSupplyDropSystem _supplyDrop = default!;
    [Dependency] private readonly SharedTacticalMapSystem _tacticalMap = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;


    private EntityQuery<ActorComponent> _actor;
    private EntityQuery<MobStateComponent> _mobStateQuery;
    private EntityQuery<OriginalRoleComponent> _originalRoleQuery;
    private EntityQuery<RankComponent> _rankQuery;
    private EntityQuery<OverwatchDataComponent> _overwatchDataQuery;
    private EntityQuery<RMCPlanetComponent> _planetQuery;

    private readonly ProtoId<DamageGroupPrototype> _bruteGroup = "Brute";
    private readonly ProtoId<DamageGroupPrototype> _burnGroup = "Burn";
    private readonly ProtoId<DamageGroupPrototype> _toxinGroup = "Toxin";

    private TimeSpan _maxProcessTime;
    private TimeSpan _nextUpdateTime;
    private TimeSpan _updateEvery;
    private readonly Dictionary<Entity<SquadTeamComponent>, Queue<EntityUid>> _toProcess = new();
    private readonly HashSet<Entity<SquadTeamComponent>> _toRemove = new();
    private float _offsetAmount = OverwatchWatchingComponent.OffsetAmount;

    private static readonly EntProtoId<ARESLogTypeComponent> LogCat = "ARESTabAnnouncementLogs";

    public override void Initialize()
    {
        _actor = GetEntityQuery<ActorComponent>();
        _mobStateQuery = GetEntityQuery<MobStateComponent>();
        _originalRoleQuery = GetEntityQuery<OriginalRoleComponent>();
        _rankQuery = GetEntityQuery<RankComponent>();
        _overwatchDataQuery = GetEntityQuery<OverwatchDataComponent>();
        _planetQuery = GetEntityQuery<RMCPlanetComponent>();

        SubscribeLocalEvent<OrbitalCannonChangedEvent>(OnOrbitalCannonChanged);
        SubscribeLocalEvent<OrbitalCannonLaunchEvent>(OnOrbitalCannonLaunch);
        SubscribeLocalEvent<OrbitalCannonSafetyChangedEvent>(OnOrbitalCannonSafetyChanged);
        SubscribeLocalEvent<RMCShipAntiAirChangedEvent>(OnAntiAirChanged);

        SubscribeLocalEvent<OverwatchConsoleComponent, BoundUIOpenedEvent>(OnBUIOpened);
        SubscribeLocalEvent<OverwatchConsoleComponent, BoundUIClosedEvent>(OnBUIClosed);
        SubscribeLocalEvent<OverwatchConsoleComponent, OverwatchTransferMarineSelectedEvent>(OnTransferMarineSelected);
        SubscribeLocalEvent<OverwatchConsoleComponent, OverwatchTransferMarineSquadEvent>(OnTransferMarineSquad);
        SubscribeLocalEvent<OverwatchConsoleComponent, TacticalMapCanDrawEvent>(OnTacticalMapCanDraw);
        SubscribeLocalEvent<OverwatchConsoleComponent, TacticalMapBlipActivatedEvent>(OnTacticalMapBlipActivated);

        SubscribeLocalEvent<OverwatchWatchingComponent, MoveInputEvent>(OnWatchingMoveInput);
        SubscribeLocalEvent<OverwatchWatchingComponent, DamageChangedEvent>(OnWatchingDamageChanged);

        SubscribeNetworkEvent<OverwatchCameraAdjustOffsetEvent>(OnCameraAdjustOffsetEvent);

        Subs.BuiEvents<OverwatchConsoleComponent>(OverwatchConsoleUI.Key, subs =>
        {
            subs.Event<OverwatchConsoleSelectSquadBuiMsg>(OnOverwatchSelectSquadBui);
            subs.Event<OverwatchViewTacticalMapBuiMsg>(OnOverwatchViewTacticalMapBui);
            subs.Event<OverwatchConsoleTakeOperatorBuiMsg>(OnOverwatchTakeOperatorBui);
            subs.Event<OverwatchConsoleStopOverwatchBuiMsg>(OnOverwatchStopBui);
            subs.Event<OverwatchConsoleSetLocationBuiMsg>(OnOverwatchSetLocationBui);
            subs.Event<OverwatchConsoleShowDeadBuiMsg>(OnOverwatchShowDeadBui);
            subs.Event<OverwatchConsoleShowHiddenBuiMsg>(OnOverwatchShowHiddenBui);
            subs.Event<OverwatchConsoleTransferMarineBuiMsg>(OnOverwatchTransferMarineBui);
            subs.Event<OverwatchConsoleWatchBuiMsg>(OnOverwatchWatchBui);
            subs.Event<OverwatchConsoleHideBuiMsg>(OnOverwatchHideBui);
            subs.Event<OverwatchConsolePromoteLeaderBuiMsg>(OnOverwatchPromoteLeaderBui);
            subs.Event<OverwatchConsoleSupplyDropLongitudeBuiMsg>(OnOverwatchSupplyDropLongitudeBui);
            subs.Event<OverwatchConsoleSupplyDropLatitudeBuiMsg>(OnOverwatchSupplyDropLatitudeBui);
            subs.Event<OverwatchConsoleSupplyDropLaunchBuiMsg>(OnOverwatchSupplyDropLaunchBui);
            subs.Event<OverwatchConsoleSupplyDropSaveBuiMsg>(OnOverwatchSupplyDropSaveBui);
            subs.Event<OverwatchConsoleSupplyDropCommentBuiMsg>(OnOverwatchSupplyDropCommentBui);
            subs.Event<OverwatchConsoleOrbitalLongitudeBuiMsg>(OnOverwatchOrbitalCoordinatesBui);
            subs.Event<OverwatchConsoleOrbitalLatitudeBuiMsg>(OnOverwatchOrbitalCoordinatesBui);
            subs.Event<OverwatchConsoleOrbitalLaunchBuiMsg>(OnOverwatchOrbitalLaunchBui);
            subs.Event<OverwatchConsoleOrbitalSaveBuiMsg>(OnOverwatchOrbitalSaveBui);
            subs.Event<OverwatchConsoleOrbitalCommentBuiMsg>(OnOverwatchOrbitalCommentBui);
            subs.Event<OverwatchConsoleSendMessageBuiMsg>(OnOverwatchSendMessageBui);
            subs.Event<OverwatchConsoleSendLeaderMessageBuiMsg>(OnOverwatchSendLeaderMessageBui);
            subs.Event<OverwatchConsoleSetSquadObjectiveBuiMsg>(OnOverwatchSetSquadObjectiveBui);
            subs.Event<OverwatchConsoleClearSquadObjectiveBuiMsg>(OnOverwatchClearSquadObjectiveBui);
        });
        Subs.CVar(_config, RMCCVars.RMCOverwatchMaxProcessTimeMilliseconds, v => _maxProcessTime = TimeSpan.FromMilliseconds(v), true);
        Subs.CVar(_config, RMCCVars.RMCOverwatchConsoleUpdateEverySeconds, v => _updateEvery = TimeSpan.FromSeconds(v), true);
    }

    private void OnOrbitalCannonChanged(ref OrbitalCannonChangedEvent ev)
    {
        var hasOrbital = ev.Cannon.Comp.Status == OrbitalCannonStatus.Chambered;
        var consoles = EntityQueryEnumerator<OverwatchConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var console))
        {
            console.HasOrbital = hasOrbital;
            Dirty(uid, console);
        }
    }

    private void OnOrbitalCannonLaunch(ref OrbitalCannonLaunchEvent ev)
    {
        var consoles = EntityQueryEnumerator<OverwatchConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var console))
        {
            console.NextOrbitalLaunch = _timing.CurTime + ev.Cooldown;
            Dirty(uid, console);
        }
    }

    private void OnAntiAirChanged(ref RMCShipAntiAirChangedEvent ev)
    {
        if (_net.IsClient)
            return;

        var consoles = EntityQueryEnumerator<OverwatchConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var console))
        {
            if (!console.ShowAntiAirStatus)
                continue;

            if (!_ui.IsUiOpen(uid, OverwatchConsoleUI.Key))
                continue;

            RefreshConsoleState((uid, console));
        }
    }

    private void OnBUIOpened(Entity<OverwatchConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (_net.IsClient)
            return;

        ent.Comp.OrbitalSafetyEngaged = _orbitalCannon.IsSafetyEngaged();
        Dirty(ent);
        RefreshConsoleState(ent);
    }

    protected virtual void OnBUIClosed(Entity<OverwatchConsoleComponent> ent, ref BoundUIClosedEvent args)
    {
        if (_net.IsClient || args.UiKey is not OverwatchConsoleUI.Key ||
            !TryComp(args.Actor, out ActorComponent? actor) ||
            !TryComp(args.Actor, out EyeComponent? eye))
        {
            return;
        }

        if (TryComp(args.Actor, out OverwatchWatchingComponent? watching) && watching.Watching is not null)
            Unwatch((args.Actor, eye), actor.PlayerSession);
    }

    private void OnTransferMarineSelected(Entity<OverwatchConsoleComponent> ent, ref OverwatchTransferMarineSelectedEvent args)
    {
        if (_net.IsClient)
            return;

        if (!TryGetEntity(args.Actor, out var actor))
            return;

        if (!TryGetEntity(args.Marine, out var marine) ||
            !_squad.TryGetMemberSquad(marine.Value, out var marineSquad) ||
            !CanUseSquadGroup(ent.Comp.Group, marineSquad.Comp.Group))
        {
            Log.Warning($"{ToPrettyString(actor)} tried to transfer invalid marine id {ToPrettyString(marine)}");
            return;
        }

        var options = new List<DialogOption>();
        foreach (var squad in GetOverwatchData(ent.Comp).Squads)
        {
            if (marineSquad.Owner == GetEntity(squad.Id))
                continue;

            options.Add(new DialogOption(squad.Name, new OverwatchTransferMarineSquadEvent(args.Actor, args.Marine, squad.Id)));
        }

        _dialog.OpenOptions(ent, actor.Value, Loc.GetString("rmc-overwatch-console-squad-selection"), options, Loc.GetString("rmc-overwatch-console-choose-marine-squad"));
    }

    private void OnTransferMarineSquad(Entity<OverwatchConsoleComponent> ent, ref OverwatchTransferMarineSquadEvent args)
    {
        if (_net.IsClient)
            return;

        if (GetEntity(args.Actor) is not { Valid: true } actor)
            return;

        var squadId = args.Squad;
        if (!GetOverwatchData(ent.Comp).Squads.TryFirstOrNull(s => s.Id == squadId, out var squad))
        {
            _popup.PopupCursor(Loc.GetString("rmc-overwatch-console-cant-transfer-squad"), actor, PopupType.LargeCaution);
            return;
        }

        if (!TryGetEntity(args.Marine, out var marineId) ||
            !_squad.TryGetMemberSquad(marineId.Value, out var currentSquad) ||
            !CanUseSquadGroup(ent.Comp.Group, currentSquad.Comp.Group))
        {
            _popup.PopupCursor(Loc.GetString("rmc-overwatch-console-marine-kia"), actor, PopupType.LargeCaution);
            return;
        }

        if (_mobState.IsDead(marineId.Value))
        {
            _popup.PopupCursor(Loc.GetString("rmc-overwatch-console-marine-is-kia", ("marineName", Name(marineId.Value))), actor, PopupType.LargeCaution);
            return;
        }

        if (!TryGetEntity(squad.Value.Id, out var newSquadEnt) ||
            !TryComp(newSquadEnt, out SquadTeamComponent? newSquadComp))
        {
            _popup.PopupCursor(Loc.GetString("rmc-overwatch-console-cant-transfer-squad"), actor, PopupType.LargeCaution);
            return;
        }

        if (_squad.TryGetSquadLeader((newSquadEnt.Value, newSquadComp), out _) &&
            HasComp<SquadLeaderComponent>(marineId))
        {
            _popup.PopupCursor(Loc.GetString("rmc-overwatch-console-transfer-aborted-squad-leader", ("squadName", squad.Value.Name)), actor, PopupType.LargeCaution);
            return;
        }

        if (currentSquad.Owner == newSquadEnt.Value)
        {
            _popup.PopupCursor(Loc.GetString("rmc-overwatch-console-marine-already-in-squad", ("marineName", Name(marineId.Value)), ("squadName", Name(newSquadEnt.Value))), actor, PopupType.LargeCaution);
            return;
        }

        if (_originalRoleQuery.TryComp(marineId, out var role) &&
            role.Job is { } job &&
            !_squad.HasSpaceForRole((newSquadEnt.Value, newSquadComp), job))
        {
            var jobName = job.Id;
            if (_prototypes.TryIndex(job, out var jobProto))
                jobName = Loc.GetString(jobProto.Name);

            _popup.PopupCursor(Loc.GetString("rmc-overwatch-console-transfer-aborted-job", ("squadName", Name(newSquadEnt.Value)), ("jobName", jobName)), actor, PopupType.LargeCaution);
            return;
        }

        var selfMsg = Loc.GetString("rmc-overwatch-console-marine-transferred", ("marineName", Name(marineId.Value)), ("oldSquad", Name(currentSquad)), ("newSquad", Name(newSquadEnt.Value)));
        _marineAnnounce.AnnounceSingle(selfMsg, actor);
        _popup.PopupCursor(selfMsg, actor, PopupType.Large);

        var targetMsg = Loc.GetString("rmc-overwatch-console-you-transferred", ("squadName", Name(newSquadEnt.Value)));
        _marineAnnounce.AnnounceSingle(targetMsg, marineId.Value);
        _popup.PopupEntity(targetMsg, marineId.Value, marineId.Value, PopupType.Large);

        _squad.AssignSquad(marineId.Value, newSquadEnt.Value, null); //We do this later so that the announcement about transfer to another squad is before the text of the squad's objectives
    }

    private void OnWatchingMoveInput(Entity<OverwatchWatchingComponent> ent, ref MoveInputEvent args)
    {
        if (!args.HasDirectionalMovement)
            return;

        TryLocalUnwatch(ent);
    }

    private void OnWatchingDamageChanged(Entity<OverwatchWatchingComponent> ent, ref DamageChangedEvent args)
    {
        if (!args.DamageIncreased || args.DamageDelta is not { } delta)
            return;

        var damage = delta.GetDamagePerGroup(_prototypes);
        var bruteDamage = damage.GetValueOrDefault(_bruteGroup);
        var burnDamage = damage.GetValueOrDefault(_burnGroup);
        var toxinDamage = damage.GetValueOrDefault(_toxinGroup);
        if (bruteDamage + burnDamage <= FixedPoint2.Zero && toxinDamage <= 10)
            return;

        TryLocalUnwatch(ent);

        foreach (var (uiEnt, uiKey) in _ui.GetActorUis(ent.Owner).ToArray())
        {
            if (uiKey is OverwatchConsoleUI.Key)
                _ui.CloseUi(uiEnt, uiKey, ent);
        }

        if (_net.IsServer)
            _popup.PopupEntity(Loc.GetString("rmc-overwatch-console-pain-kicked-out"), ent, ent, PopupType.MediumCaution);
    }

    private void OnOverwatchSelectSquadBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleSelectSquadBuiMsg args)
    {
        if (_net.IsServer)
        {
            if (!TryGetEntity(args.Squad, out var squad) ||
                !TryComp(squad, out SquadTeamComponent? squadComp) ||
                !CanUseSquadGroup(ent.Comp.Group, squadComp.Group))
            {
                Log.Warning($"{ToPrettyString(args.Actor)} tried to select invalid squad id {ToPrettyString(squad)}");
                return;
            }

            if (TryComp(ent, out SupplyDropComputerComponent? supplyComputer))
                _supplyDrop.SetSquad((ent, supplyComputer), Prototype(squad.Value)?.ID);
        }

        ent.Comp.Squad = args.Squad;
        ent.Comp.Operator = Identity.Name(args.Actor, EntityManager);
        Dirty(ent);
    }

    private void OnOrbitalCannonSafetyChanged(ref OrbitalCannonSafetyChangedEvent ev)
    {
        var consoles = EntityQueryEnumerator<OverwatchConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var console))
        {
            console.OrbitalSafetyEngaged = ev.Engaged;
            Dirty(uid, console);
        }
    }

    private bool TryGetSelectedSquad(Entity<OverwatchConsoleComponent> ent, out Entity<SquadTeamComponent?> squad)
    {
        squad = default;
        if (!TryGetEntity(ent.Comp.Squad, out var squadId) ||
            !TryComp(squadId, out SquadTeamComponent? squadComp) ||
            !CanUseSquadGroup(ent.Comp.Group, squadComp.Group))
        {
            return false;
        }

        squad = (squadId.Value, squadComp);
        return true;
    }

    private void OnOverwatchViewTacticalMapBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchViewTacticalMapBuiMsg args)
    {
        _tacticalMap.OpenComputerMap(ent.Owner, args.Actor);
    }

    private void OnOverwatchTakeOperatorBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleTakeOperatorBuiMsg args)
    {
        ent.Comp.Operator = Identity.Name(args.Actor, EntityManager);
        Dirty(ent);
    }

    private void OnOverwatchStopBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleStopOverwatchBuiMsg args)
    {
        ent.Comp.Squad = null;
        ent.Comp.Operator = null;
        Dirty(ent);
    }

    private void OnOverwatchSetLocationBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleSetLocationBuiMsg args)
    {
        if (args.Location < OverwatchLocation.Min || args.Location > OverwatchLocation.Max)
            return;

        ent.Comp.Location = args.Location;
        Dirty(ent);
    }

    private void OnOverwatchShowDeadBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleShowDeadBuiMsg args)
    {
        ent.Comp.ShowDead = args.Show;
        Dirty(ent);
    }

    private void OnOverwatchShowHiddenBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleShowHiddenBuiMsg args)
    {
        ent.Comp.ShowHidden = args.Show;
        Dirty(ent);
    }

    private void OnOverwatchTransferMarineBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleTransferMarineBuiMsg args)
    {
        if (_net.IsClient)
            return;

        if (ent.Comp.Squad is not { } selectedSquad)
            return;

        var options = new List<DialogOption>();
        if (GetOverwatchData(ent.Comp).Marines.TryGetValue(selectedSquad, out var marines))
        {
            foreach (var marine in marines)
            {
                var option = new DialogOption
                {
                    Text = $"{marine.Name}",
                    Event = new OverwatchTransferMarineSelectedEvent(GetNetEntity(args.Actor), marine.Id),
                };

                options.Add(option);
            }
        }

        _dialog.OpenOptions(ent, args.Actor, Loc.GetString("rmc-overwatch-console-transfer-marine-title"), options, Loc.GetString("rmc-overwatch-console-choose-marine-transfer"));
    }

    private void OnOverwatchWatchBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleWatchBuiMsg args)
    {
        if (!args.UiKey.Equals(OverwatchConsoleUI.Key) || args.Target == default)
            return;

        if (HasComp<ScopingComponent>(args.Actor))
        {
            if (_net.IsServer)
            {
                _popup.PopupCursor(Loc.GetString("rmc-overwatch-console-scoped"), args.Actor, PopupType.MediumCaution);
            }
            return;
        }

        if (_net.IsClient)
        {
            Watch(args.Actor, default);
            return;
        }

        if (!TryGetEntity(args.Target, out var target))
            return;

        if (ent.Comp.Squad is not { } selectedSquad)
            return;

        var targetNet = args.Target;
        var state = GetOverwatchBuiState(ent);
        var validMarineCamera = state.Marines.TryGetValue(selectedSquad, out var selectedMarines) &&
                                selectedMarines.Any(marine => marine.Id == targetNet && marine.Camera != default);
        var validTripodCamera = state.Cameras.TryGetValue(selectedSquad, out var selectedCameras) &&
                                selectedCameras.Any(camera => camera.Id == targetNet);

        if (!validMarineCamera && !validTripodCamera)
            return;

        Entity<OverwatchCameraComponent?> camera;
        if (!_inventory.TryGetInventoryEntity<OverwatchCameraComponent>(target.Value, out camera))
        {
            if (!TryComp(target, out RMCOverwatchTripodCameraComponent? tripod) ||
                !tripod.Deployed ||
                tripod.Squad != GetEntity(selectedSquad) ||
                !TryComp(target, out OverwatchCameraComponent? tripodCamera))
            {
                return;
            }

            camera = (target.Value, tripodCamera);
        }

        if (TryComp(args.Actor, out OverwatchWatchingComponent? watching) &&
            watching.Watching == camera.Owner &&
            TryComp(args.Actor, out ActorComponent? actor) &&
            TryComp(args.Actor, out EyeComponent? eye))
        {
            Unwatch((args.Actor, eye), actor.PlayerSession);
            return;
        }

        Watch(args.Actor, camera);
    }

    private void OnTacticalMapCanDraw(Entity<OverwatchConsoleComponent> ent, ref TacticalMapCanDrawEvent args)
    {
        if (HasComp<MarineCommunicationsComputerComponent>(ent))
            return;

        if (!TryComp(args.Channel, out TacticalMapChannelComponent? channel) ||
            channel.Scope != TacticalMapChannelScope.Squad ||
            channel.OwnerId is not { } squad ||
            squad != ent.Comp.Squad)
        {
            args.Cancelled = true;
        }
    }

    private void OnTacticalMapBlipActivated(Entity<OverwatchConsoleComponent> ent, ref TacticalMapBlipActivatedEvent args)
    {
        if (args.Handled || _net.IsClient)
            return;

        args.Handled = true;
        if (!TryGetSelectedSquad(ent, out var squad) ||
            !TryComp(args.Target, out SquadMemberComponent? member) ||
            member.Squad != squad.Owner)
        {
            _popup.PopupCursor("You need to be overwatching that marines squad.", args.Actor, PopupType.MediumCaution);
            return;
        }

        if (!ent.Comp.ShowHidden && IsHidden(ent, GetNetEntity(args.Target)))
        {
            _popup.PopupCursor("That marine is hidden from overwatch.", args.Actor, PopupType.MediumCaution);
            return;
        }

        if (!_inventory.TryGetInventoryEntity<OverwatchCameraComponent>(args.Target, out var camera))
        {
            _popup.PopupCursor("That marine has no camera to watch.", args.Actor, PopupType.MediumCaution);
            return;
        }

        if (HasComp<ScopingComponent>(args.Actor))
        {
            _popup.PopupCursor("You're too busy peering through optics.", args.Actor, PopupType.MediumCaution);
            return;
        }

        Watch(args.Actor, camera);
    }

    private void OnOverwatchHideBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleHideBuiMsg args)
    {
        if (_net.IsClient)
        {
            if (args.Hide)
                ent.Comp.Hidden.Add(args.Target);
            else
                ent.Comp.Hidden.Remove(args.Target);

            Dirty(ent);
            return;
        }

        if (args.Target == default || !TryGetEntity(args.Target, out var target))
            return;

        if (!HasComp<SquadMemberComponent>(target))
            return;

        if (args.Hide)
            ent.Comp.Hidden.Add(args.Target);
        else
            ent.Comp.Hidden.Remove(args.Target);

        Dirty(ent);
        RefreshConsoleState(ent);
    }

    private void OnOverwatchPromoteLeaderBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsolePromoteLeaderBuiMsg args)
    {
        if (_net.IsClient)
            return;

        if (!TryGetSelectedSquad(ent, out var squad) ||
            !TryGetEntity(args.Target, out var target) ||
            !TryComp(target, out SquadMemberComponent? member) ||
            member.Squad != squad.Owner)
        {
            Log.Warning($"{ToPrettyString(args.Actor)} tried to promote invalid squad leader target {args.Target}");
            return;
        }

        _squad.PromoteSquadLeader((target.Value, member), args.Actor, args.Icon);
        RefreshConsoleState(ent);
    }

    private void OnOverwatchSupplyDropLongitudeBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleSupplyDropLongitudeBuiMsg args)
    {
        _supplyDrop.SetLongitude(ent.Owner, args.Longitude);
    }

    private void OnOverwatchSupplyDropLatitudeBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleSupplyDropLatitudeBuiMsg args)
    {
        _supplyDrop.SetLatitude(ent.Owner, args.Latitude);
    }

    private void OnOverwatchSupplyDropLaunchBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleSupplyDropLaunchBuiMsg args)
    {
        if (_net.IsClient)
            return;

        if (!TryComp(ent, out SupplyDropComputerComponent? computer))
            return;

        _supplyDrop.TryLaunchSupplyDropPopup((ent, computer), args.Actor);
        RefreshConsoleState(ent);
    }

    private void OnOverwatchSupplyDropSaveBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleSupplyDropSaveBuiMsg args)
    {
        if (_net.IsClient)
            return;

        SaveLocation(ent, ent.Comp.SavedSupplyDropLocations, args.Longitude, args.Latitude);
    }

    private void OnOverwatchSupplyDropCommentBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleSupplyDropCommentBuiMsg args)
    {
        SaveLocationComment(ent, ent.Comp.SavedSupplyDropLocations, args.Index, args.Comment);
    }

    private void OnOverwatchOrbitalCoordinatesBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleOrbitalLongitudeBuiMsg args)
    {
        ent.Comp.OrbitalCoordinates = new Vector2i(args.Longitude, ent.Comp.OrbitalCoordinates.Y);
        Dirty(ent);
    }

    private void OnOverwatchOrbitalCoordinatesBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleOrbitalLatitudeBuiMsg args)
    {
        ent.Comp.OrbitalCoordinates = new Vector2i(ent.Comp.OrbitalCoordinates.X, args.Latitude);
        Dirty(ent);
    }

    private void OnOverwatchOrbitalLaunchBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleOrbitalLaunchBuiMsg args)
    {
        if (!ent.Comp.CanOrbitalBombardment)
            return;

        if (!_orbitalCannon.TryGetClosestCannon(ent, out var cannon))
            return;

        EntityUid squad = default;
        if (TryGetEntity(ent.Comp.Squad, out var squadNullable))
            squad = squadNullable.Value;

        _orbitalCannon.Fire(cannon, ent.Comp.OrbitalCoordinates, args.Actor, squad);
    }

    private void OnOverwatchOrbitalSaveBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleOrbitalSaveBuiMsg args)
    {
        if (_net.IsClient)
            return;

        SaveLocation(ent, ent.Comp.SavedOrbitalLocations, args.Longitude, args.Latitude);
    }

    private void OnOverwatchOrbitalCommentBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleOrbitalCommentBuiMsg args)
    {
        SaveLocationComment(ent, ent.Comp.SavedOrbitalLocations, args.Index, args.Comment);
    }

    private void SaveLocation(
        Entity<OverwatchConsoleComponent> ent,
        OverwatchSavedLocation?[] locations,
        int longitude,
        int latitude)
    {
        if (locations.Length == 0)
            return;

        if (locations.Any(location =>
                location is { } saved &&
                saved.Longitude == longitude &&
                saved.Latitude == latitude))
        {
            return;
        }

        var index = Array.IndexOf(locations, null);
        if (index < 0)
        {
            Array.Copy(locations, 1, locations, 0, locations.Length - 1);
            index = locations.Length - 1;
        }

        locations[index] = new OverwatchSavedLocation(longitude, latitude, string.Empty);
        Dirty(ent);
    }

    private void SaveLocationComment(
        Entity<OverwatchConsoleComponent> ent,
        OverwatchSavedLocation?[] locations,
        int index,
        string comment)
    {
        if (index < 0 || index >= locations.Length)
            return;

        if (locations[index] is not { } location)
            return;

        if (comment.Length > 50)
            comment = comment[..50];

        if (location.Comment == comment)
            return;

        locations[index] = location with { Comment = comment };
        Dirty(ent);
    }

    private void OnOverwatchSendMessageBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleSendMessageBuiMsg args)
    {
        if (_net.IsClient)
            return;

        if (!ent.Comp.CanMessageSquad)
        {
            SendOverwatchMessageResult(ent, args.Actor, false);
            return;
        }

        var message = args.Message.Trim();
        if (message.Length > 200)
            message = message[..200];

        if (string.IsNullOrWhiteSpace(message))
        {
            SendOverwatchMessageResult(ent, args.Actor, false);
            return;
        }

        if (!TryGetEntity(ent.Comp.Squad, out var squad) ||
            Prototype(squad.Value) is not { } squadProto ||
            !TryComp(squad.Value, out SquadTeamComponent? squadTeam))
        {
            SendOverwatchMessageResult(ent, args.Actor, false);
            return;
        }

        if (!_squad.TryStartAnnouncementCooldown((squad.Value, squadTeam), out var remaining))
        {
            _popup.PopupCursor(
                Loc.GetString("rmc-overwatch-console-announcement-cooldown", ("seconds", (int) Math.Ceiling(remaining.TotalSeconds))),
                args.Actor,
                PopupType.SmallCaution);
            SendOverwatchMessageResult(ent, args.Actor, false);
            return;
        }

        _adminLog.Add(LogType.RMCMarineAnnounce, $"{ToPrettyString(args.Actor)} sent {squadProto.Name} squad message: {message}");
        _core.CreateARESLog(ent, LogCat, (string)$"{Name(args.Actor)} sent a squad announcement: {message}");

        var squadColor = squadTeam.AccessibleColor ?? squadTeam.Color;
        var chatMessage = Loc.GetString("rmc-overwatch-console-announce-message",
            ("color", squadColor.ToHex()),
            ("operatorName", Name(args.Actor)),
            ("message", message));

        RMCAnnouncementOverlay? overlay = ent.Comp.AnnouncementOverlay is { } preset
            ? new RMCAnnouncementOverlay(
                preset,
                FormattedMessage.EscapeText(message),
                args.Actor,
                Title: Loc.GetString("rmc-announcement-title-overwatch-squad", ("squad", Name(squad.Value).ToUpperInvariant())),
                Accent: squadColor)
            : null;

        _marineAnnounce.AnnounceSquad(chatMessage, squad.Value, overlay: overlay);

        var coordinates = TransformSystem.GetMapCoordinates(ent);
        var players = Filter.Empty().AddInRange(coordinates, 12, Player, EntityManager);
        players.RemoveWhereAttachedEntity(HasComp<XenoComponent>);

        var userMsg = Loc.GetString("rmc-overwatch-console-squad-message-sent", ("squadName", Name(squad.Value)), ("message", message));
        var author = CompOrNull<ActorComponent>(args.Actor)?.PlayerSession.UserId;
        _rmcChat.ChatMessageToMany(userMsg, userMsg, players, ChatChannel.Local, author: author);
        SendOverwatchMessageResult(ent, args.Actor, true);
    }

    private void SendOverwatchMessageResult(EntityUid console, EntityUid actor, bool sent)
    {
        _ui.ServerSendUiMessage(
            console,
            OverwatchConsoleUI.Key,
            new OverwatchConsoleSendMessageResultBuiMsg(sent),
            actor);
    }

    private void OnOverwatchSendLeaderMessageBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleSendLeaderMessageBuiMsg args)
    {
        if (_net.IsClient || !ent.Comp.CanMessageSquad)
            return;

        var message = args.Message[..Math.Min(args.Message.Length, 200)].Trim();

        if (string.IsNullOrWhiteSpace(message) ||
            !TryGetSelectedSquad(ent, out var squad) ||
            squad.Comp is not { } squadTeam)
        {
            return;
        }

        EntityUid? leader = null;
        var leaders = EntityQueryEnumerator<SquadLeaderComponent, SquadMemberComponent>();
        while (leaders.MoveNext(out var uid, out _, out var member))
        {
            if (member.Squad == squad.Owner)
            {
                leader = uid;
                break;
            }
        }

        if (leader == null || _mobState.IsDead(leader.Value))
        {
            _popup.PopupCursor(Loc.GetString("rmc-overwatch-console-no-squad-leader"), args.Actor, PopupType.MediumCaution);
            return;
        }

        if (!_squad.TryStartAnnouncementCooldown((squad.Owner, squadTeam), out _))
            return;

        _adminLog.Add(LogType.RMCMarineAnnounce, $"{ToPrettyString(args.Actor)} sent squad leader message: {message}");
        _core.CreateARESLog(ent, LogCat, (string)$"{Name(args.Actor)} sent a squad leader announcement: {message}");
        _marineAnnounce.AnnounceSingle(Loc.GetString("rmc-overwatch-console-announce-leader-message", ("operatorName", Name(args.Actor)), ("message", message)), leader.Value);
        _popup.PopupCursor(Loc.GetString("rmc-overwatch-console-leader-message-sent", ("leader", Name(leader.Value))), args.Actor, PopupType.Medium);
    }

    private void OnOverwatchSetSquadObjectiveBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleSetSquadObjectiveBuiMsg args)
    {
        if (_net.IsClient)
            return;

        var time = _timing.CurTime;
        if (time < ent.Comp.LastObjectiveUpdate + ent.Comp.MessageCooldown)
            return;

        if (!TryGetSelectedSquad(ent, out var squad) ||
            Prototype(squad.Owner) is not { } squadProto)
        {
            return;
        }

        if (args.Type is not (SquadObjectiveType.Primary or SquadObjectiveType.Secondary))
            return;

        var objective = args.Objective.Trim();
        if (objective.Length > 200)
            objective = objective[..200];

        if (objective.Length == 0)
            return;

        _squad.SetSquadObjective(squad, args.Type, objective);

        ent.Comp.LastObjectiveUpdate = time;
        Dirty(ent);

        _adminLog.Add(LogType.RMCMarineAnnounce, $"{ToPrettyString(args.Actor)} set {args.Type} objective for {Name(squad.Owner)} squad: {objective}");

        var objectiveTypeName = args.Type switch
        {
            SquadObjectiveType.Primary => Loc.GetString("rmc-overwatch-console-objective-primary"),
            SquadObjectiveType.Secondary => Loc.GetString("rmc-overwatch-console-objective-secondary"),
            _ => args.Type.ToString()
        };

        _marineAnnounce.AnnounceSquad(Loc.GetString("rmc-overwatch-console-announce-objective-updated", ("operatorName", Name(args.Actor)), ("objectiveType", objectiveTypeName), ("objective", objective)), squadProto.ID);

        var coordinates = TransformSystem.GetMapCoordinates(ent);
        var players = Filter.Empty().AddInRange(coordinates, 12, Player, EntityManager);
        players.RemoveWhereAttachedEntity(HasComp<XenoComponent>);

        var userMsg = Loc.GetString("rmc-overwatch-console-objective-updated", ("squadName", Name(squad.Owner)), ("objectiveType", objectiveTypeName), ("objective", objective));
        var author = CompOrNull<ActorComponent>(args.Actor)?.PlayerSession.UserId;
        _rmcChat.ChatMessageToMany(userMsg, userMsg, players, ChatChannel.Local, author: author);
    }

    private void OnOverwatchClearSquadObjectiveBui(Entity<OverwatchConsoleComponent> ent, ref OverwatchConsoleClearSquadObjectiveBuiMsg args)
    {
        if (_net.IsClient)
            return;

        if (args.Type is not (SquadObjectiveType.Primary or SquadObjectiveType.Secondary))
            return;

        var time = _timing.CurTime;
        if (time < ent.Comp.LastObjectiveUpdate + ent.Comp.MessageCooldown)
            return;

        if (!TryGetSelectedSquad(ent, out var squad) ||
            Prototype(squad.Owner) is not { } squadProto)
        {
            return;
        }

        var objectiveTypeName = args.Type switch
        {
            SquadObjectiveType.Primary => Loc.GetString("rmc-overwatch-console-objective-primary"),
            SquadObjectiveType.Secondary => Loc.GetString("rmc-overwatch-console-objective-secondary"),
            _ => args.Type.ToString()
        };

        // Get objective text before removing it
        var cancelledObjective = string.Empty;
        if (_squad.TryGetSquadObjective(squad, args.Type, out var objectiveText))
        {
            cancelledObjective = objectiveText;
        }

        _squad.RemoveSquadObjective(squad, args.Type);

        ent.Comp.LastObjectiveUpdate = time;
        Dirty(ent);

        _adminLog.Add(LogType.RMCMarineAnnounce, $"{ToPrettyString(args.Actor)} cancelled {args.Type} objective for {Name(squad.Owner)} squad");

        _marineAnnounce.AnnounceSquad(Loc.GetString("rmc-overwatch-console-announce-objective-cancelled", ("operatorName", Name(args.Actor)), ("objectiveType", objectiveTypeName), ("objective", cancelledObjective)), squadProto.ID);

        var coordinates = TransformSystem.GetMapCoordinates(ent);
        var players = Filter.Empty().AddInRange(coordinates, 12, Player, EntityManager);
        players.RemoveWhereAttachedEntity(HasComp<XenoComponent>);

        var userMsg = Loc.GetString("rmc-overwatch-console-objective-cancelled", ("squadName", Name(squad.Owner)), ("objectiveType", objectiveTypeName), ("objective", cancelledObjective));
        var author = CompOrNull<ActorComponent>(args.Actor)?.PlayerSession.UserId;
        _rmcChat.ChatMessageToMany(userMsg, userMsg, players, ChatChannel.Local, author: author);
    }

    protected virtual void Watch(Entity<ActorComponent?, EyeComponent?> watcher, Entity<OverwatchCameraComponent?> toWatch)
    {
    }

    protected virtual void Unwatch(Entity<EyeComponent?> watcher, ICommonSession player)
    {
        if (!Resolve(watcher, ref watcher.Comp))
            return;

        _eye.SetOffset(watcher, Vector2.Zero);
        _eye.SetTarget(watcher, null);
    }

    public OverwatchConsoleBuiState GetOverwatchBuiState(Entity<OverwatchConsoleComponent> console)
    {
        return WithAntiAirStatus(console, GetOverwatchBuiState(console.Comp));
    }

    private OverwatchConsoleBuiState WithAntiAirStatus(Entity<OverwatchConsoleComponent> console, OverwatchConsoleBuiState state)
    {
        if (!console.Comp.ShowAntiAirStatus)
            return state;

        return new OverwatchConsoleBuiState(state.Squads, state.Marines, state.Cameras, _antiAir.GetStatus(console.Owner));
    }

    private void OnCameraAdjustOffsetEvent(OverwatchCameraAdjustOffsetEvent args, EntitySessionEventArgs session)
    {
        if (session.SenderSession.AttachedEntity is not { } actor ||
            GetNetEntity(actor) != args.Actor ||
            !HasComp<OverwatchWatchingComponent>(actor))
        {
            return;
        }

        ApplyCameraOffset(args.Actor, args.Direction);
    }

    private void ApplyCameraOffset(NetEntity actorNetEntity, OverwatchDirection direction)
    {
        if (!TryGetEntity(actorNetEntity, out var watchedUid) ||
            !EntityManager.TryGetComponent<EyeComponent>(watchedUid.Value, out var eye) ||
            !HasComp<OverwatchWatchingComponent>(GetEntity(actorNetEntity)))
            return;

        Vector2 offsetDelta = direction switch
        {
            OverwatchDirection.North => new Vector2(0, _offsetAmount),
            OverwatchDirection.South => new Vector2(0, -_offsetAmount),
            OverwatchDirection.East => new Vector2(_offsetAmount, 0),
            OverwatchDirection.West => new Vector2(-_offsetAmount, 0),
            _ => Vector2.Zero
        };

        if (offsetDelta == Vector2.Zero)
        {
            _eye.SetOffset(eye.Owner, Vector2.Zero);
            SetViewerOffset(eye.Owner, Vector2.Zero);
            return;
        }

        var offsetLimit = new Vector2(_offsetAmount, _offsetAmount);
        offsetDelta = new Vector2(
            Math.Clamp(offsetDelta.X, -offsetLimit.X, offsetLimit.X),
            Math.Clamp(offsetDelta.Y, -offsetLimit.Y, offsetLimit.Y)
        );

        _eye.SetOffset(eye.Owner, offsetDelta);
        SetViewerOffset(eye.Owner, offsetDelta);
    }

    protected virtual void SetViewerOffset(EntityUid watcher, Vector2 offset)
    {
    }

    private (List<OverwatchSquad> Squads, Dictionary<NetEntity, List<OverwatchMarine>> Marines) GetOverwatchData(OverwatchConsoleComponent console)
    {
        var squads = new List<OverwatchSquad>();
        var marines = new Dictionary<NetEntity, List<OverwatchMarine>>();
        var query = EntityQueryEnumerator<SquadTeamComponent>();
        while (query.MoveNext(out var uid, out var team))
        {
            if (!CanUseSquadGroup(console.Group, team.Group))
                continue;

            var netUid = GetNetEntity(uid);
            NetEntity? leaderId = null;
            if (_squad.TryGetSquadLeader((uid, team), out var leader))
                leaderId = GetNetEntity(leader.Owner);

            var squad = new OverwatchSquad(netUid, Name(uid), team.Color, leaderId, team.CanSupplyDrop, team.LeaderIcon, new Dictionary<SquadObjectiveType, string>(team.Objectives));
            var members = marines.GetOrNew(netUid);

            foreach (var member in team.Members)
            {
                if (_overwatchDataQuery.CompOrNull(member)?.Marine is { } data)
                    members.Add(data);
            }

            squads.Add(squad);
        }

        return (squads, marines);
    }

    private OverwatchConsoleBuiState GetOverwatchBuiState(OverwatchConsoleComponent console)
    {
        var (squads, marines) = GetOverwatchData(console);
        var cameras = new Dictionary<NetEntity, List<OverwatchTripodCamera>>();
        var cameraQuery = EntityQueryEnumerator<RMCOverwatchTripodCameraComponent>();
        while (cameraQuery.MoveNext(out var cameraId, out var camera))
        {
            if (!camera.Deployed ||
                !HasComp<OverwatchCameraComponent>(cameraId) ||
                camera.Squad is not { } squad ||
                !TryComp(squad, out SquadTeamComponent? team))
            {
                continue;
            }

            if (console.Group != "ADMINISTRATOR" && team.Group != console.Group)
                continue;

            var squadId = GetNetEntity(squad);
            if (!squads.Any(s => s.Id == squadId))
                continue;

            var coordinates = TransformSystem.GetMapCoordinates(cameraId);
            if (!_map.TryGetMap(coordinates.MapId, out var map))
                continue;

            var location = _planetQuery.HasComp(map)
                ? OverwatchLocation.Planet
                : OverwatchLocation.Ship;
            var areaName = _area.TryGetArea(coordinates, out _, out var area) ? area.Name : string.Empty;
            cameras.GetOrNew(squadId).Add(
                new OverwatchTripodCamera(
                    GetNetEntity(cameraId),
                    _tripod.GetDisplayLabel((cameraId, camera)),
                    areaName,
                    location));
        }

        return new OverwatchConsoleBuiState(squads, marines, cameras);
    }

    private void RefreshConsoleState(Entity<OverwatchConsoleComponent> console)
    {
        if (_net.IsClient)
            return;

        _ui.SetUiState(console.Owner, OverwatchConsoleUI.Key, GetOverwatchBuiState(console));
    }

    private static bool CanUseSquadGroup(string consoleGroup, string squadGroup)
    {
        return consoleGroup == AdministratorGroup || consoleGroup == squadGroup;
    }

    public bool IsHidden(Entity<OverwatchConsoleComponent> console, NetEntity marine)
    {
        return console.Comp.Hidden.Contains(marine);
    }

    private void TryLocalUnwatch(Entity<OverwatchWatchingComponent> ent)
    {
        if (_net.IsClient && Player.LocalEntity == ent.Owner && Player.LocalSession != null)
            Unwatch(ent.Owner, Player.LocalSession);
        else if (TryComp(ent, out ActorComponent? actor))
            Unwatch(ent.Owner, actor.PlayerSession);
    }

    private void ProcessData()
    {
        if (_net.IsClient)
        {
            _toProcess.Clear();
            return;
        }

        try
        {
            var time = _timing.CurTime;
            if (_toProcess.Count > 0)
            {
                foreach (var (squadId, membersQueue) in _toProcess)
                {
                    if (TerminatingOrDeleted(squadId))
                    {
                        _toRemove.Add(squadId);
                        continue;
                    }

                    MapCoordinates? leaderCoords = null;
                    if (_squad.TryGetSquadLeader(squadId, out var leader))
                        leaderCoords = TransformSystem.GetMapCoordinates(leader);

                    while (membersQueue.TryDequeue(out var member))
                    {
                        if (_timing.CurTime > time + _maxProcessTime)
                            break;

                        if (TerminatingOrDeleted(member))
                            continue;

                        // to ignore cryo'd marines
                        var xform = Transform(member);
                        if (!_map.TryGetMap(xform.MapID, out var mapId) ||
                            _map.IsPaused(mapId.Value))
                        {
                            continue;
                        }

                        var coords = TransformSystem.GetMapCoordinates(member);
                        var name = Identity.Name(member, EntityManager);
                        var mobState = _mobStateQuery.CompOrNull(member)?.CurrentState ?? MobState.Alive;
                        var ssd = !_actor.HasComp(member);
                        var role = _originalRoleQuery.CompOrNull(member)?.Job;
                        var rank = _rankQuery.CompOrNull(member)?.Rank;
                        var location = _planetQuery.HasComp(mapId) ? OverwatchLocation.Planet : OverwatchLocation.Ship;
                        var areaName = _area.TryGetArea(coords, out _, out var areaProto)
                            ? areaProto.Name
                            : string.Empty;
                        var netMember = GetNetEntity(member);
                        var roleOverride = CompOrNull<RMCVendorRoleOverrideComponent>(member)?.GiveSquadRoleName ?? CompOrNull<UsedSkillPamphletComponent>(member)?.JobTitle;

                        Vector2? leaderDistance = null;
                        if (member != leader.Owner &&
                            leaderCoords != null &&
                            leaderCoords.Value.MapId == coords.MapId)
                        {
                            leaderDistance = leaderCoords.Value.Position - coords.Position;
                        }

                        _inventory.TryGetInventoryEntity<OverwatchCameraComponent>(member, out var camera);

                        var data = EnsureComp<OverwatchDataComponent>(member);
                        data.Marine = new OverwatchMarine(
                            netMember,
                            GetNetEntity(camera),
                            name,
                            mobState,
                            ssd,
                            role,
                            location == OverwatchLocation.Planet,
                            location,
                            areaName,
                            leaderDistance,
                            rank,
                            roleOverride
                        );
                        Dirty(member, data);
                    }

                    if (membersQueue.Count == 0)
                        _toRemove.Add(squadId);
                }

                foreach (var squad in _toRemove)
                {
                    _toProcess.Remove(squad);
                }

                return;
            }

            var query = EntityQueryEnumerator<SquadTeamComponent>();
            while (query.MoveNext(out var squadId, out var squadComp))
            {
                var queue = _toProcess.GetOrNew((squadId, squadComp));
                foreach (var member in squadComp.Members)
                {
                    queue.Enqueue(member);
                }
            }
        }
        catch
        {
            _toProcess.Clear();
            throw;
        }
    }

    private void UpdateConsoles()
    {
        if (_net.IsClient)
            return;

        var time = _timing.CurTime;
        if (time < _nextUpdateTime)
            return;

        _nextUpdateTime = time + _updateEvery;

        var states = new Dictionary<string, OverwatchConsoleBuiState>();
        var query = EntityQueryEnumerator<OverwatchConsoleComponent>();
        while (query.MoveNext(out var uid, out var console))
        {
            if (!_ui.IsUiOpen(uid, OverwatchConsoleUI.Key))
                continue;

            if (!states.TryGetValue(console.Group, out var state))
            {
                state = GetOverwatchBuiState(console);
                states[console.Group] = state;
            }

            _ui.SetUiState(uid, OverwatchConsoleUI.Key, WithAntiAirStatus((uid, console), state));
        }
    }

    public override void Update(float frameTime)
    {
        ProcessData();
        UpdateConsoles();
    }
}
