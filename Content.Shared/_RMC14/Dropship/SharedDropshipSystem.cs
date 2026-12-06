using System.Collections.Generic;
using System.Linq;
using Content.Shared._RMC14.AntiAir;
using Content.Shared._RMC14.Announce;
using Content.Shared._RMC14.ARES;
using Content.Shared._RMC14.ARES.Logs;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Dropship.AttachmentPoint;
using Content.Shared._RMC14.Dropship.Utility.Components;
using Content.Shared._RMC14.Dropship.Weapon;
using Content.Shared._RMC14.Evacuation;
using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Thunderdome;
using Content.Shared._RMC14.Tracker;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Announce;
using Content.Shared._RMC14.Xenonids.Maturing;
using Content.Shared.Access.Systems;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.UserInterface;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Dropship;

public abstract class SharedDropshipSystem : EntitySystem
{
    [Dependency] protected readonly SharedAudioSystem Audio = default!;

    [Dependency] private readonly AreaSystem _areas = default!;
    [Dependency] private readonly ISharedAdminLogManager _adminLog = default!;
    [Dependency] private readonly RMCShipAntiAirSystem _antiAir = default!;
    [Dependency] private readonly IConfigurationManager _config = default!;
    [Dependency] private readonly SharedContainerSystem _container = default!;
    [Dependency] private readonly ARESCoreSystem _core = default!;
    [Dependency] private readonly SharedGameTicker _gameTicker = default!;
    [Dependency] private readonly SharedMarineAnnounceSystem _marineAnnounce = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SkillsSystem _skills = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedXenoAnnounceSystem _xenoAnnounce = default!;

    private TimeSpan _dropshipInitialDelay;
    private TimeSpan _hijackInitialDelay;

    private static readonly EntProtoId<ARESLogTypeComponent> LogCat = "ARESTabDropshipLogs";
    private static readonly EntProtoId<RMCAnnouncementPresetComponent> LZDesignatedOverlay = "RMCAnnouncementMarineCommand";
    private static readonly EntProtoId<RMCAnnouncementPresetComponent> LZDesignatedAutoOverlay = "RMCAnnouncementMarineCommandNoPortrait";

    public override void Initialize()
    {
        SubscribeLocalEvent<DropshipComponent, MapInitEvent>(OnDropshipMapInit);

        SubscribeLocalEvent<DropshipNavigationComputerComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<DropshipNavigationComputerComponent, ActivatableUIOpenAttemptEvent>(OnUIOpenAttempt);
        SubscribeLocalEvent<DropshipNavigationComputerComponent, AfterActivatableUIOpenEvent>(OnNavigationOpen);
        SubscribeLocalEvent<DropshipNavigationComputerComponent, DropshipLockoutOverrideDoAfterEvent>(OnNavigationLockoutOverride);
        SubscribeLocalEvent<DropshipNavigationComputerComponent, GettingAttackedAttemptEvent>(OnGettingAttackedAttempt);

        SubscribeLocalEvent<DropshipTerminalComponent, ActivateInWorldEvent>(OnDropshipTerminalActivateInWorld, before: [typeof(ActivatableUISystem), typeof(ActivatableUIRequiresAccessSystem)]);
        SubscribeLocalEvent<DropshipTerminalComponent, ActivatableUIOpenAttemptEvent>(OnTerminalOpenAttempt);
        SubscribeLocalEvent<DropshipTerminalComponent, AfterActivatableUIOpenEvent>(OnTerminalOpen);

        SubscribeLocalEvent<DropshipWeaponPointComponent, MapInitEvent>(OnAttachmentPointMapInit);
        SubscribeLocalEvent<DropshipWeaponPointComponent, EntityTerminatingEvent>(OnAttachmentPointRemove);
        SubscribeLocalEvent<DropshipWeaponPointComponent, ExaminedEvent>(OnAttachmentExamined);
        SubscribeLocalEvent<DropshipWeaponPointComponent, InteractHandEvent>(OnInteract);

        SubscribeLocalEvent<DropshipUtilityPointComponent, MapInitEvent>(OnAttachmentPointMapInit);
        SubscribeLocalEvent<DropshipUtilityPointComponent, EntityTerminatingEvent>(OnAttachmentPointRemove);

        SubscribeLocalEvent<DropshipEnginePointComponent, MapInitEvent>(OnAttachmentPointMapInit);
        SubscribeLocalEvent<DropshipEnginePointComponent, EntityTerminatingEvent>(OnAttachmentPointRemove);
        SubscribeLocalEvent<DropshipEnginePointComponent, ExaminedEvent>(OnEngineExamined);

        SubscribeLocalEvent<DropshipElectronicSystemPointComponent, MapInitEvent>(OnAttachmentPointMapInit);
        SubscribeLocalEvent<DropshipElectronicSystemPointComponent, EntityTerminatingEvent>(OnAttachmentPointRemove);
        SubscribeLocalEvent<DropshipElectronicSystemPointComponent, ExaminedEvent>(OnElectronicSystemExamined);
        SubscribeLocalEvent<DropshipElectronicSystemPointComponent, InteractHandEvent>(OnInteract);

        Subs.BuiEvents<DropshipNavigationComputerComponent>(DropshipNavigationUiKey.Key,
            subs =>
            {
                subs.Event<DropshipNavigationLaunchMsg>(OnDropshipNavigationLaunchMsg);
                subs.Event<DropshipNavigationCancelMsg>(OnDropshipNavigationCancelMsg);
            });

        Subs.BuiEvents<DropshipNavigationComputerComponent>(DropshipHijackerUiKey.Key,
            subs =>
            {
                subs.Event<DropshipHijackerDestinationChosenBuiMsg>(OnHijackerDestinationChosenMsg);
            });

        Subs.BuiEvents<DropshipTerminalComponent>(DropshipTerminalUiKey.Key,
            subs =>
            {
                subs.Event<DropshipTerminalSummonDropshipMsg>(OnTerminalSummon);
            });

        Subs.CVar(_config, RMCCVars.RMCDropshipInitialDelayMinutes, v => _dropshipInitialDelay = TimeSpan.FromMinutes(v), true);
        Subs.CVar(_config, RMCCVars.RMCDropshipHijackInitialDelayMinutes, v => _hijackInitialDelay = TimeSpan.FromMinutes(v), true);
    }

    private void OnDropshipMapInit(Entity<DropshipComponent> ent, ref MapInitEvent args)
    {
        var children = Transform(ent).ChildEnumerator;
        while (children.MoveNext(out var uid))
        {
            if (TerminatingOrDeleted(uid))
                continue;

            if (HasComp<DropshipWeaponPointComponent>(uid) ||
                HasComp<DropshipEnginePointComponent>(uid) ||
                HasComp<DropshipUtilityPointComponent>(uid) ||
                HasComp<DropshipElectronicSystemPointComponent>(uid))
            {
                ent.Comp.AttachmentPoints.Add(uid);
            }
        }

        var ev = new DropshipMapInitEvent();
        RaiseLocalEvent(ent, ref ev);
    }

    private void OnMapInit(Entity<DropshipNavigationComputerComponent> ent, ref MapInitEvent args)
    {
        if (Transform(ent).ParentUid is { Valid: true } parent &&
            IsShuttle(parent))
        {
            EnsureComp<DropshipComponent>(parent);
        }
    }

    private void OnUIOpenAttempt(Entity<DropshipNavigationComputerComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (HasComp<XenoComponent>(args.User) && !HasComp<DropshipHijackerComponent>(args.User))
        {
            args.Cancel();
            return;
        }

        var xform = Transform(ent);
        if (TryComp(xform.ParentUid, out DropshipComponent? dropship) &&
            dropship.Crashed)
        {
            args.Cancel();
            return;
        }

        if (!TryDropshipLaunchPopup(ent, args.User, true))
        {
            args.Cancel();
            return;
        }

        var lockedOutRemaining = ent.Comp.LockedOutUntil - _timing.CurTime;
        if (lockedOutRemaining > TimeSpan.Zero && !HasComp<DropshipHijackerComponent>(args.User))
        {
            args.Cancel();
            _popup.PopupClient(Loc.GetString("rmc-dropship-locked-out", ("minutes", (int)lockedOutRemaining.TotalMinutes)), ent, args.User, PopupType.MediumCaution);

            if (_skills.HasSkill(args.User, ent.Comp.Skill, ent.Comp.FlyBySkillLevel))
            {
                var ev = new DropshipLockoutOverrideDoAfterEvent();
                var doAfter = new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(20), ev, ent, ent)
                {
                    BreakOnMove = true,
                    BreakOnDamage = true,
                    BreakOnRest = true,
                    DuplicateCondition = DuplicateConditions.SameEvent,
                    CancelDuplicate = true
                };
                _doAfter.TryStartDoAfter(doAfter);
            }
            return;
        }

        if (lockedOutRemaining <= TimeSpan.Zero && HasComp<DropshipHijackerComponent>(args.User))
        {
            args.Cancel();

            var ev = new DropshipLockoutDoAfterEvent();
            var doAfter = new DoAfterArgs(EntityManager, args.User, TimeSpan.FromSeconds(3), ev, ent, ent)
            {
                BreakOnMove = true,
                BreakOnDamage = true,
                BreakOnRest = true,
                DuplicateCondition = DuplicateConditions.SameEvent,
                CancelDuplicate = true
            };
            _doAfter.TryStartDoAfter(doAfter);
            return;
        }

        // Queen only from here on.
        if (!HasComp<DropshipHijackerComponent>(args.User))
            return;

        args.Cancel();

        if (!TryDropshipHijackPopup(ent, args.User, false))
            return;

        var destinations = _antiAir.GetHijackDestinations();

        _ui.OpenUi(ent.Owner, DropshipHijackerUiKey.Key, args.User);
        _ui.SetUiState(ent.Owner, DropshipHijackerUiKey.Key, new DropshipHijackerBuiState(destinations));
    }

    private void OnNavigationOpen(Entity<DropshipNavigationComputerComponent> ent, ref AfterActivatableUIOpenEvent args)
    {
        RefreshUI(ent);
    }

    private void OnNavigationLockoutOverride(Entity<DropshipNavigationComputerComponent> ent, ref DropshipLockoutOverrideDoAfterEvent args)
    {
        var lockedOutRemaining = ent.Comp.LockedOutUntil - _timing.CurTime;
        var reduction = lockedOutRemaining / 10 + TimeSpan.FromSeconds(20);
        ent.Comp.LockedOutUntil -= reduction;
        Dirty(ent);

        if (ent.Comp.LockedOutUntil < _timing.CurTime)
        {
            _ui.CloseUis(ent.Owner);
            _popup.PopupClient(Loc.GetString("rmc-dropship-locked-out-bypass-complete"), ent, args.User, PopupType.Medium);
            return;
        }

        _popup.PopupClient(Loc.GetString("rmc-dropship-locked-out-bypass"), ent, args.User, PopupType.Medium);
    }

    private void OnGettingAttackedAttempt(Entity<DropshipNavigationComputerComponent> ent, ref GettingAttackedAttemptEvent args)
    {
        if (!HasComp<XenoComponent>(args.Attacker))
            return;

        if (!TryStopLaunchAlarm(ent))
            return;

        Audio.PlayPvs(ent.Comp.LaunchAlarmForcedShutdownSound, ent);
        _popup.PopupEntity(Loc.GetString("rmc-dropship-launch-alarm-xeno-shutdown", ("console", ent)), args.Attacker);
    }

    private void OnDropshipTerminalActivateInWorld(Entity<DropshipTerminalComponent> ent, ref ActivateInWorldEvent args)
    {
        var user = args.User;
        if (!HasComp<XenoComponent>(user))
        {
            // not handled -> Open the UI for marines.
            return;
        }

        args.Handled = true;
        if (_net.IsClient)
            return;

        if (!HasComp<DropshipHijackerComponent>(user))
        {
            _popup.PopupEntity(Loc.GetString("rmc-dropship-terminal-clueless", ("terminal", ent.Owner)), user, user);
            return;
        }

        if (!TryDropshipLaunchPopup(ent, user, false))
            return;

        if (!TryDropshipHijackPopup(ent, user, false))
            return;

        var userTransform = Transform(user);
        var closestDestination = FindClosestLZ(userTransform);
        if (closestDestination == null)
        {
            _popup.PopupEntity(Loc.GetString("rmc-dropship-no-destinations-nearby"), user, user, PopupType.MediumCaution);
            return;
        }

        if (closestDestination.Value.Comp1.Ship != null)
        {
            _popup.PopupEntity(Loc.GetString("rmc-dropship-already-incoming"), user, user, PopupType.MediumCaution);
            return;
        }

        if (Count<PrimaryLandingZoneComponent>() > 0 &&
            !HasComp<PrimaryLandingZoneComponent>(closestDestination))
        {
            _popup.PopupEntity(Loc.GetString("rmc-dropship-not-primary-shuttle"), user, user, PopupType.MediumCaution);
            return;
        }

        var dropships = EntityQueryEnumerator<DropshipComponent, TransformComponent>();
        while (dropships.MoveNext(out var uid, out var dropship, out var xform))
        {
            if (dropship.Crashed || IsInFTL(uid))
                continue;

            if (HasComp<ThunderdomeMapComponent>(xform.MapUid))
                continue;

            var computerQuery = EntityQueryEnumerator<DropshipNavigationComputerComponent>();
            while (computerQuery.MoveNext(out var computerId, out var computer))
            {
                if (!computer.Hijackable)
                    continue;

                if (Transform(computerId).GridUid == uid &&
                    FlyTo((computerId, computer), closestDestination.Value, user))
                {
                    _popup.PopupEntity(Loc.GetString("rmc-dropship-call-to-location"), user, user, PopupType.LargeCaution);

                    var locationName = "Unknown";
                    if (_areas.TryGetArea(closestDestination.Value, out _, out var areaProto))
                        locationName = areaProto.Name;

                    _xenoAnnounce.AnnounceSameHiveDefaultSound(user, $"The Queen has commanded the metal bird to the hive at {locationName}");
                    return;
                }
            }
        }

        _popup.PopupEntity(Loc.GetString("rmc-dropship-none-available"), user, user, PopupType.LargeCaution);
    }

    private void OnTerminalOpenAttempt(Entity<DropshipTerminalComponent> terminal, ref ActivatableUIOpenAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (HasComp<XenoComponent>(args.User))
            args.Cancel();
    }

    private void OnTerminalOpen(Entity<DropshipTerminalComponent> terminal, ref AfterActivatableUIOpenEvent args)
    {
        if (!_ui.IsUiOpen(terminal.Owner, DropshipTerminalUiKey.Key, args.Actor))
            return;

        var closestLZ = FindClosestLZ(terminal);
        if (closestLZ is not { } lz)
        {
            var failedState = new DropshipTerminalBuiState(Loc.GetString("rmc-dropship-terminal-unknown-location"), []);
            _ui.SetUiState(terminal.Owner, DropshipTerminalUiKey.Key, failedState);
            return;
        }

        var dropships = new List<DropshipEntry>();
        var dropshipQuery = EntityQueryEnumerator<DropshipComponent>();
        while (dropshipQuery.MoveNext(out var uid, out var _))
        {
            var computerQuery = EntityQueryEnumerator<DropshipNavigationComputerComponent>();
            while (computerQuery.MoveNext(out var computerId, out var computer))
            {
                // Restricted shuttles can opt out of hijacking, so this filters them out of planetside terminals.
                if (!computer.Hijackable)
                    continue;

                // On a different grid => not the associated computer.
                if (Transform(computerId).GridUid != uid)
                    continue;

                dropships.Add(new DropshipEntry(GetNetEntity(computerId), Name(uid)));
            }
        }

        var state = new DropshipTerminalBuiState(Name(lz), dropships);
        _ui.SetUiState(terminal.Owner, DropshipTerminalUiKey.Key, state);
    }

    private void OnTerminalSummon(Entity<DropshipTerminalComponent> terminal, ref DropshipTerminalSummonDropshipMsg args)
    {
        if (_net.IsClient)
            return;

        if (!_ui.IsUiOpen(terminal.Owner, DropshipTerminalUiKey.Key, args.Actor))
            return;

        if (!TryGetEntity(args.Id, out var computerId) ||
            !TryComp<DropshipNavigationComputerComponent>(computerId, out var computer) ||
            !computer.Hijackable)
        {
            Log.Warning($"{ToPrettyString(args.Actor)} tried to remotely pilot a invalid dropship");
            return;
        }

        var closestDestination = FindClosestLZ(terminal);
        if (closestDestination == null)
        {
            _popup.PopupEntity(Loc.GetString("rmc-dropship-no-destinations-nearby"), terminal, args.Actor, PopupType.MediumCaution);
            return;
        }

        if (closestDestination.Value.Comp1.Ship is { } ship)
        {
            if (HasComp<FTLComponent>(ship))
            {
                _popup.PopupEntity(Loc.GetString("rmc-dropship-already-incoming"), terminal, args.Actor, PopupType.MediumCaution);
            }
            else
            {
                _popup.PopupEntity(Loc.GetString("rmc-dropship-already-here"), terminal, args.Actor, PopupType.MediumCaution);
            }
            return;
        }

        if (!computer.RemoteControl)
        {
            _popup.PopupEntity(Loc.GetString("rmc-dropship-no-remote-control"), terminal, args.Actor, PopupType.MediumCaution);
            return;
        }

        if (!TryDropshipLaunchPopup(terminal, args.Actor, false))
            return;

        if (!FlyTo((computerId.Value, computer), closestDestination.Value, args.Actor))
        {
            _popup.PopupEntity(Loc.GetString("rmc-dropship-busy"), terminal, args.Actor, PopupType.MediumCaution);
            return;
        }

        _ui.CloseUi(terminal.Owner, DropshipTerminalUiKey.Key, args.Actor);
        _popup.PopupEntity(Loc.GetString("rmc-dropship-now-on-its-way"), terminal, args.Actor, PopupType.Medium);
    }

    private void OnAttachmentPointMapInit<TComp, TEvent>(Entity<TComp> ent, ref TEvent args) where TComp : IComponent?
    {
        if (_net.IsClient)
            return;

        if (TryGetGridDropship(ent, out var dropship))
        {
            dropship.Comp.AttachmentPoints.Add(ent);
            Dirty(dropship);
        }
    }

    private void OnAttachmentPointRemove<TComp, TEvent>(Entity<TComp> ent, ref TEvent args) where TComp : IComponent?
    {
        if (TryGetGridDropship(ent, out var dropship))
        {
            dropship.Comp.AttachmentPoints.Remove(ent);
            Dirty(dropship);
        }
    }

    private void OnAttachmentExamined(Entity<DropshipWeaponPointComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(DropshipWeaponPointComponent)))
        {
            if (TryGetAttachmentContained(ent, ent.Comp.WeaponContainerSlotId, out var weapon))
                args.PushText(Loc.GetString("rmc-dropship-attached", ("attachment", weapon)));

            if (TryGetAttachmentContained(ent, ent.Comp.AmmoContainerSlotId, out var ammo))
            {
                args.PushText(Loc.GetString("rmc-dropship-weapons-point-ammo", ("ammo", ammo)));

                if (TryComp(ammo, out DropshipAmmoComponent? ammoComp))
                {
                    args.PushText(Loc.GetString("rmc-dropship-weapons-rounds-left",
                        ("current", ammoComp.Rounds),
                        ("max", (ammoComp.MaxRounds))));
                }
            }
        }
    }

    private void OnEngineExamined(Entity<DropshipEnginePointComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(DropshipWeaponPointComponent)))
        {
            if (TryGetAttachmentContained(ent, ent.Comp.ContainerId, out var attachment))
                args.PushText(Loc.GetString("rmc-dropship-attached", ("attachment", attachment)));
        }
    }

    private void OnElectronicSystemExamined(Entity<DropshipElectronicSystemPointComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(DropshipWeaponPointComponent)))
        {
            if (TryGetAttachmentContained(ent, ent.Comp.ContainerId, out var attachment))
                args.PushText(Loc.GetString("rmc-dropship-attached", ("attachment", attachment)));
        }
    }

    private void OnDropshipNavigationLaunchMsg(Entity<DropshipNavigationComputerComponent> ent,
        ref DropshipNavigationLaunchMsg args)
    {
        var user = args.Actor;

        if (!TryGetEntity(args.Target, out var destination))
        {
            Log.Warning($"{ToPrettyString(user)} tried to launch to invalid dropship destination {args.Target}");
            return;
        }

        if (!HasComp<DropshipDestinationComponent>(destination))
        {
            Log.Warning(
                $"{ToPrettyString(args.Actor)} tried to launch to invalid dropship destination {ToPrettyString(destination)}");
            return;
        }

        if (!IsDestinationAllowed(ent, destination.Value, out var reason))
        {
            if (!string.IsNullOrWhiteSpace(reason))
                _popup.PopupEntity(reason, ent, args.Actor, PopupType.MediumCaution);

            Log.Warning($"{ToPrettyString(args.Actor)} tried to launch {ToPrettyString(ent)} to disallowed destination {ToPrettyString(destination.Value)}");
            return;
        }

        if (!CanPlayerLaunchToDestination(ent, destination.Value, out reason))
        {
            if (!string.IsNullOrWhiteSpace(reason))
                _popup.PopupEntity(reason, ent, args.Actor, PopupType.MediumCaution);

            Log.Warning($"{ToPrettyString(args.Actor)} tried to launch {ToPrettyString(ent)} to route-locked destination {ToPrettyString(destination.Value)}");
            return;
        }

        FlyTo(ent, destination.Value, user);

        var grid = _transform.GetGrid((ent.Owner, Transform(ent.Owner)));
        if (grid != null)
            _core.CreateARESLog(ent.Comp.Faction, LogCat, (string)$"{Name(args.Actor)} launched the {Name(grid.Value)} to {Name(destination.Value)}");
    }

    private void OnDropshipNavigationCancelMsg(Entity<DropshipNavigationComputerComponent> ent,
        ref DropshipNavigationCancelMsg args)
    {
        var grid = _transform.GetGrid((ent.Owner, Transform(ent.Owner)));
        if (!TryComp(grid, out FTLComponent? ftl) || !TryComp(grid, out DropshipComponent? dropship))
            return;

        if (dropship.Destination != dropship.DepartureLocation ||
            _timing.CurTime + dropship.CancelFlightTime >= ftl.StateTime.End)
            return;

        ftl.StateTime.End = _timing.CurTime + dropship.CancelFlightTime;
        Dirty(grid.Value, dropship);
        RefreshUI();
    }

    private void OnHijackerDestinationChosenMsg(Entity<DropshipNavigationComputerComponent> ent,
        ref DropshipHijackerDestinationChosenBuiMsg args)
    {
        _ui.CloseUi(ent.Owner, DropshipHijackerUiKey.Key, args.Actor);

        if (!TryGetEntity(args.Destination, out var destination))
        {
            Log.Warning($"{ToPrettyString(args.Actor)} tried to hijack to invalid destination");
            return;
        }

        if (!HasComp<DropshipHijackDestinationComponent>(destination))
        {
            Log.Warning(
                $"{ToPrettyString(args.Actor)} tried to hijack to invalid destination {ToPrettyString(destination)}");
            return;
        }

        if (!TryComp(ent, out TransformComponent? xform) ||
            !xform.ParentUid.Valid)
        {
            return;
        }

        var originalDestination = destination.Value;
        var antiAirEv = new RMCGetHijackDestinationEvent(xform.ParentUid, originalDestination, args.Actor);
        RaiseLocalEvent(ref antiAirEv);

        if (!HasComp<DropshipHijackDestinationComponent>(antiAirEv.Destination))
        {
            Log.Warning($"{ToPrettyString(args.Actor)} tried to hijack to invalid redirected destination {ToPrettyString(antiAirEv.Destination)}");
            return;
        }

        if (FlyTo(ent, antiAirEv.Destination, args.Actor, true) &&
            xform.ParentUid.Valid)
        {
            var dropship = EnsureComp<DropshipComponent>(xform.ParentUid);
            dropship.Crashed = true;
            Dirty(xform.ParentUid, dropship);

            var resolvedEv = new RMCDropshipHijackAntiAirResolvedEvent(
                xform.ParentUid,
                args.Actor,
                originalDestination,
                antiAirEv.Destination,
                antiAirEv.AntiAirConsole,
                antiAirEv.OriginalZone,
                antiAirEv.DivertedZone,
                antiAirEv.Deterrence,
                antiAirEv.DeterrenceSound,
                antiAirEv.DeterrenceShakeIntensity,
                antiAirEv.DeterrenceShakeDuration);
            RaiseLocalEvent(ref resolvedEv);

            var ev = new DropshipHijackStartEvent(xform.ParentUid);
            RaiseLocalEvent(ref ev);
        }
    }

    protected bool TryStopLaunchAlarm(Entity<DropshipComponent> dropship, DropshipNavigationComputerComponent? navigationComputerComponent = null)
    {
        if (dropship.Comp.LaunchAlarmEntity == null)
            return false;

        Del(dropship.Comp.LaunchAlarmEntity);
        dropship.Comp.LaunchAlarmEntity = null;
        Dirty(dropship);

        if (navigationComputerComponent != null)
            return false;

        var query = Transform(dropship).ChildEnumerator;
        while (query.MoveNext(out var child))
        {
            if (!TryComp(child, out DropshipNavigationComputerComponent? navigationComputer))
                continue;

            navigationComputer.LaunchAlarmStatus = false;
            Dirty(child, navigationComputer);
            break;
        }

        return true;
    }

    protected bool TryStopLaunchAlarm(Entity<DropshipNavigationComputerComponent> navigationComputer)
    {
        if (!TryGetGridDropship(navigationComputer, out var dropship) || dropship.Comp.LaunchAlarmEntity == null)
            return false;

        Del(dropship.Comp.LaunchAlarmEntity);
        dropship.Comp.LaunchAlarmEntity = null;
        Dirty(dropship);

        navigationComputer.Comp.LaunchAlarmStatus = false;
        Dirty(navigationComputer);

        return true;
    }

    /// <summary>
    ///     Relay interaction events to the entity stored within the Weapon Point.
    /// </summary>
    private void OnInteract(Entity<DropshipWeaponPointComponent> ent, ref InteractHandEvent args)
    {
        var slot = _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.WeaponContainerSlotId);
        RelayInteractToContained(slot, ref args);
    }

    /// <summary>
    ///     Relay interaction events to the entity stored within the Electronic Point.
    /// </summary>
    private void OnInteract(Entity<DropshipElectronicSystemPointComponent> ent, ref InteractHandEvent args)
    {
        var slot = _container.EnsureContainer<ContainerSlot>(ent, ent.Comp.ContainerId);
        RelayInteractToContained(slot, ref args);
    }

    private void RelayInteractToContained(ContainerSlot slot, ref InteractHandEvent args)
    {
        var deployer= slot.ContainedEntity;
        if (!HasComp<RMCEquipmentDeployerComponent>(deployer))
            return;

        var ev = new InteractHandEvent(args.User, args.Target);
        RaiseLocalEvent(deployer.Value, ev);
        args.Handled = ev.Handled;
    }

    public virtual bool FlyTo(Entity<DropshipNavigationComputerComponent> computer,
        EntityUid destination,
        EntityUid? user,
        bool hijack = false,
        float? startupTime = null,
        float? hyperspaceTime = null,
        bool offset = false)
    {
        return false;
    }

    protected virtual void RefreshUI()
    {
    }

    protected virtual void RefreshUI(Entity<DropshipNavigationComputerComponent> computer)
    {
    }

    protected virtual bool IsShuttle(EntityUid dropship)
    {
        return false;
    }

    protected virtual bool IsInFTL(EntityUid dropship)
    {
        return false;
    }

    protected bool IsDestinationAllowed(
        Entity<DropshipNavigationComputerComponent> computer,
        EntityUid destination,
        out string reason)
    {
        reason = string.Empty;

        if (!TryComp(destination, out DropshipDestinationComponent? destinationComp))
        {
            reason = Loc.GetString("rmc-dropship-destination-unavailable");
            return false;
        }

        if (computer.Comp.PlanetOnly &&
            !IsPlanetsideDestination(destination))
        {
            reason = Loc.GetString("rmc-dropship-planetside-only");
            return false;
        }

        if (destinationComp.Reserved &&
            !computer.Comp.RequiresRestrictedDestination)
        {
            reason = Loc.GetString("rmc-dropship-destination-reserved");
            return false;
        }

        // Always check the blacklist.
        if (MatchesAny(destinationComp.LandingTags, computer.Comp.DeniedLandingTags))
        {
            reason = Loc.GetString("rmc-dropship-destination-blocked-tags");
            return false;
        }

        if (!computer.Comp.RequiresRestrictedDestination)
            return true;

        // Restricted shuttle routing stays on the shared dropship path, but applies an extra destination filter once a console opts into it.
        if (!destinationComp.Enabled ||
            destinationComp.LandingClasses.Count == 0 &&
            destinationComp.LandingTags.Count == 0)
        {
            reason = Loc.GetString("rmc-dropship-destination-not-configured");
            return false;
        }

        var allowedDockClasses = RMCShuttleDocking.GetAllowedDockClasses(computer.Comp.ShuttleDockingClass);

        if (allowedDockClasses.Length > 0 &&
            !destinationComp.LandingClasses.Any(allowedDockClasses.Contains))
        {
            reason = Loc.GetString("rmc-dropship-destination-invalid-class");
            return false;
        }

        if (computer.Comp.AllowedLandingTags.Count > 0 &&
            !MatchesAny(destinationComp.LandingTags, computer.Comp.AllowedLandingTags))
        {
            reason = Loc.GetString("rmc-dropship-destination-invalid-tags");
            return false;
        }

        return true;
    }

    protected bool CanPlayerLaunchToDestination(
        Entity<DropshipNavigationComputerComponent> computer,
        EntityUid destination,
        out string reason)
    {
        reason = string.Empty;
        if (!computer.Comp.PlayerDestinationLockEnabled)
            return true;

        if (computer.Comp.PlayerAllowedDestination == destination)
            return true;

        reason = Loc.GetString("rmc-dropship-destination-unavailable");
        return false;
    }

    public bool CanUseDestination(
        Entity<DropshipNavigationComputerComponent> computer,
        EntityUid destination,
        out string reason)
    {
        // First validate routing rules, then validate transient destination state such as occupation and fit.
        if (!IsDestinationAllowed(computer, destination, out reason))
            return false;

        if (!TryComp(destination, out DropshipDestinationComponent? destinationComp))
        {
            reason = Loc.GetString("rmc-dropship-destination-unavailable");
            return false;
        }

        var shuttle = Transform(computer).GridUid;
        if (destinationComp.Ship is { } occupiedBy &&
            shuttle != occupiedBy)
        {
            reason = Loc.GetString("rmc-dropship-destination-occupied");
            return false;
        }

        if (!TryGetDockingBounds(computer, out var shuttleBounds, out reason))
            return false;

        if (destinationComp.DockBounds is { } dockBounds &&
            !TryValidateDockFit(dockBounds, shuttleBounds, out reason))
        {
            return false;
        }

        return true;
    }

    public void ConfigureRestrictedNavigationComputer(
        Entity<DropshipNavigationComputerComponent?> computer,
        bool hijackable,
        bool planetOnly,
        bool requiresRestrictedDestination,
        IReadOnlyCollection<string>? allowedLandingTags = null,
        IReadOnlyCollection<string>? deniedLandingTags = null)
    {
        if (!Resolve(computer, ref computer.Comp, false))
            return;

        // Restricted shuttle routing rules can be pushed in at load time by systems such as ERT.
        computer.Comp.Hijackable = hijackable;
        computer.Comp.PlanetOnly = planetOnly;
        computer.Comp.RequiresRestrictedDestination = requiresRestrictedDestination;
        computer.Comp.AllowedLandingTags = allowedLandingTags?.ToList() ?? [];
        computer.Comp.DeniedLandingTags = deniedLandingTags?.ToList() ?? [];
        Dirty(computer, computer.Comp);
    }

    public void SetDestinationShip(Entity<DropshipDestinationComponent?> destination, EntityUid? ship)
    {
        if (!Resolve(destination, ref destination.Comp, false))
            return;

        // Track the occupying shuttle on the destination itself so both UI and launch validation see it as reserved.
        destination.Comp.Ship = ship;
        Dirty(destination, destination.Comp);
    }

    protected bool IsPlanetsideDestination(EntityUid destination)
    {
        var xform = Transform(destination);
        return xform.GridUid is { } grid && HasComp<RMCPlanetComponent>(grid) ||
               HasComp<RMCPlanetComponent>(xform.MapUid);
    }

    private bool TryGetDockingBounds(
        Entity<DropshipNavigationComputerComponent> computer,
        out Box2 bounds,
        out string reason)
    {
        if (computer.Comp.DockingBounds is { } dockingBounds)
        {
            bounds = dockingBounds;
            reason = string.Empty;
            return true;
        }

        if (Transform(computer).GridUid is not { } grid ||
            !TryComp<MapGridComponent>(grid, out var gridComp))
        {
            bounds = default;
            reason = Loc.GetString("rmc-dropship-invalid-docking-footprint");
            return false;
        }

        bounds = gridComp.LocalAABB;
        reason = string.Empty;
        return true;
    }

    private static bool MatchesAny(IReadOnlyCollection<string> left, IReadOnlyCollection<string> right)
    {
        if (left.Count == 0 || right.Count == 0)
            return false;

        return left.Any(right.Contains);
    }

    private static bool TryValidateDockFit(Box2 destination, Box2 shuttle, out string reason)
    {
        var destinationSize = FormatBoundsSize(destination);
        var shuttleSize = FormatBoundsSize(shuttle);

        // Compare the shuttle footprint against each destination edge so oversized craft fail with a precise clearance reason.
        if (shuttle.Left < destination.Left)
        {
            reason = Robust.Shared.Localization.Loc.GetString("rmc-dropship-clearance-port",
                ("shuttleSize", shuttleSize),
                ("destinationSize", destinationSize));
            return false;
        }

        if (shuttle.Right > destination.Right)
        {
            reason = Robust.Shared.Localization.Loc.GetString("rmc-dropship-clearance-starboard",
                ("shuttleSize", shuttleSize),
                ("destinationSize", destinationSize));
            return false;
        }

        if (shuttle.Bottom < destination.Bottom)
        {
            reason = Robust.Shared.Localization.Loc.GetString("rmc-dropship-clearance-aft",
                ("shuttleSize", shuttleSize),
                ("destinationSize", destinationSize));
            return false;
        }

        if (shuttle.Top > destination.Top)
        {
            reason = Robust.Shared.Localization.Loc.GetString("rmc-dropship-clearance-forward",
                ("shuttleSize", shuttleSize),
                ("destinationSize", destinationSize));
            return false;
        }

        reason = string.Empty;
        return true;
    }

    private static string FormatBoundsSize(Box2 bounds)
    {
        var size = bounds.Size;
        return $"{FormatDimension(size.X)}x{FormatDimension(size.Y)}";
    }

    private static string FormatDimension(float value)
    {
        var rounded = MathF.Round(value, 2);
        var nearestInt = MathF.Round(rounded);
        if (Math.Abs(rounded - nearestInt) < 0.01f)
            return nearestInt.ToString("0");

        return rounded.ToString("0.##");
    }

    private bool TryDropshipLaunchPopup(EntityUid computer, EntityUid user, bool predicted)
    {
        var roundDuration = _gameTicker.RoundDuration();
        if (roundDuration < _dropshipInitialDelay)
        {
            var minutesLeft = Math.Max(1, (int)(_dropshipInitialDelay - roundDuration).TotalMinutes);
            var msg = Loc.GetString("rmc-dropship-pre-flight-fueling", ("minutes", minutesLeft));

            if (predicted)
                _popup.PopupClient(msg, computer, user, PopupType.MediumCaution);
            else
                _popup.PopupEntity(msg, computer, user, PopupType.MediumCaution);

            return false;
        }

        return true;
    }

    protected bool TryDropshipHijackPopup(EntityUid computer, Entity<DropshipHijackerComponent?> user, bool predicted)
    {
        var roundDuration = _gameTicker.RoundDuration();
        if (HasComp<DropshipHijackerComponent>(user) && roundDuration < _hijackInitialDelay)
        {
            var minutesLeft = Math.Max(1, (int)(_hijackInitialDelay - roundDuration).TotalMinutes);
            var msg = Loc.GetString("rmc-dropship-pre-hijack", ("minutes", minutesLeft));

            if (predicted)
                _popup.PopupClient(msg, computer, user, PopupType.MediumCaution);
            else
                _popup.PopupEntity(msg, computer, user, PopupType.MediumCaution);

            return false;
        }

        var map = _transform.GetMap(user.Owner);

        // Prevent shipside hijacks by immature queens.
        if (HasComp<XenoMaturingComponent>(user) &&
            !HasComp<RMCPlanetComponent>(map) ||
            // Prevent double hijack.
            TryComp(map, out EvacuationProgressComponent? evacuation) &&
            evacuation.DropShipCrashed)
        {
            var msg = Loc.GetString("rmc-dropship-invalid-hijack");

            if (predicted)
                _popup.PopupClient(msg, computer, user, PopupType.MediumCaution);
            else
                _popup.PopupEntity(msg, computer, user, PopupType.MediumCaution);

            return false;
        }

        return true;
    }

    public bool TryDesignatePrimaryLZ(
        EntityUid actor,
        EntityUid lz)
    {
        if (!HasComp<DropshipDestinationComponent>(lz))
        {
            Log.Warning($"{ToPrettyString(actor)} tried to designate as primary LZ entity {ToPrettyString(lz)} with no {nameof(DropshipDestinationComponent)}!");
            return false;
        }

        if (Count<PrimaryLandingZoneComponent>() > 0)
        {
            Log.Warning($"{ToPrettyString(actor)} tried to designate as primary LZ entity {ToPrettyString(lz)} when one already exists!");
            return false;
        }

        if (!HasComp<RMCPlanetComponent>(_transform.GetGrid(lz)) &&
            !HasComp<RMCPlanetComponent>(_transform.GetMap(lz)))
        {
            Log.Warning($"{ToPrettyString(actor)} tried to designate entity {ToPrettyString(lz)} on the warship as primary LZ!");
            return false;
        }

        if (GetPrimaryLZCandidates().All(candidate => candidate.Owner != lz))
        {
            Log.Warning($"{ToPrettyString(actor)} tried to designate invalid primary LZ entity {ToPrettyString(lz)}!");
            return false;
        }

        _adminLog.Add(LogType.RMCPrimaryLZ, $"{ToPrettyString(actor):player} designated {ToPrettyString(lz):lz} as primary landing zone");

        EnsureComp<PrimaryLandingZoneComponent>(lz);
        EnsureComp<RMCTrackableComponent>(lz);
        RefreshUI();

        var changed = new PrimaryLandingZoneChangedEvent(lz, actor);
        RaiseLocalEvent(ref changed);

        var message = Loc.GetString("rmc-announcement-ares-lz-designated", ("name", Name(lz)));
        var overlayText = Loc.GetString("rmc-announcement-lz-designated-overlay", ("name", Name(lz)));
        var overlay = Exists(actor)
            ? new RMCAnnouncementOverlay(LZDesignatedOverlay, overlayText, actor)
            : new RMCAnnouncementOverlay(LZDesignatedAutoOverlay, overlayText);

        _marineAnnounce.AnnounceARESStaging(actor, message, overlay: overlay);

        return true;
    }

    public IEnumerable<Entity<MetaDataComponent>> GetPrimaryLZCandidates()
    {
        if (Count<PrimaryLandingZoneComponent>() != 0)
            yield break;

        var landingZoneQuery = EntityQueryEnumerator<DropshipDestinationComponent, MetaDataComponent, TransformComponent>();
        while (landingZoneQuery.MoveNext(out var uid, out _, out var metaData, out var xform))
        {
            if (!HasComp<RMCPlanetComponent>(xform.ParentUid) &&
                !HasComp<RMCPlanetComponent>(xform.MapUid))
            {
                continue;
            }

            yield return (uid, metaData);
        }
    }

    public bool TryGetGridDropship(EntityUid ent, out Entity<DropshipComponent> dropship)
    {
        if (TryComp(ent, out TransformComponent? xform) &&
            xform.GridUid is { } grid &&
            !TerminatingOrDeleted(grid) &&
            TryComp(xform.GridUid, out DropshipComponent? dropshipComp))
        {
            dropship = (grid, dropshipComp);
            return true;
        }

        dropship = default;
        return false;
    }

    public bool IsWeaponAttached(Entity<DropshipWeaponComponent?> weapon)
    {
        if (!Resolve(weapon, ref weapon.Comp, false) ||
            !TryGetGridDropship(weapon, out var dropship))
        {
            return false;
        }

        if (!_container.TryGetContainingContainer((weapon, null), out var container) ||
            !dropship.Comp.AttachmentPoints.Contains(container.Owner))
        {
            return false;
        }

        return true;
    }
    // wtf why was it private
    public bool TryGetAttachmentContained(
        EntityUid point,
        string containerId,
        out EntityUid contained)
    {
        contained = default;
        if (!_container.TryGetContainer(point, containerId, out var container) ||
            container.ContainedEntities.Count == 0)
        {
            return false;
        }

        contained = container.ContainedEntities[0];
        return true;
    }

    public bool IsInFlight(Entity<DropshipComponent?> dropship)
    {
        if (!Resolve(dropship, ref dropship.Comp, false))
            return false;

        return dropship.Comp.State == FTLState.Travelling || dropship.Comp.State == FTLState.Arriving;
    }

    public bool IsOnDropship(EntityUid entity)
    {
        var grid = _transform.GetGrid(entity);
        return HasComp<DropshipComponent>(grid);
    }

    public bool IsOnDropship(EntityCoordinates coordinates)
    {
        var grid = _transform.GetGrid(coordinates);
        return HasComp<DropshipComponent>(grid);
    }

    public Entity<DropshipDestinationComponent, TransformComponent>? FindClosestLZ(TransformComponent userTransform)
    {
        Entity<DropshipDestinationComponent, TransformComponent>? closestDestination = null;
        var destinations = EntityQueryEnumerator<DropshipDestinationComponent, TransformComponent>();
        while (destinations.MoveNext(out var uid, out var destination, out var xform))
        {
            if (xform.MapID != userTransform.MapID)
                continue;

            if (closestDestination == null)
            {
                closestDestination = (uid, destination, xform);
                continue;
            }

            if (userTransform.Coordinates.TryDistance(EntityManager, xform.Coordinates, out var distance) &&
                userTransform.Coordinates.TryDistance(EntityManager,
                    closestDestination.Value.Comp2.Coordinates,
                    out var oldDistance) &&
                distance < oldDistance)
            {
                closestDestination = (uid, destination, xform);
            }
        }
        return closestDestination;
    }

    public Entity<DropshipDestinationComponent, TransformComponent>? FindClosestLZ(EntityUid entity)
    {
        if (TryComp(entity, out TransformComponent? transform))
            return FindClosestLZ(transform);

        return null;
    }
}
