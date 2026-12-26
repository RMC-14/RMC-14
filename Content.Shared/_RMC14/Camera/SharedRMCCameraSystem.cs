using System.Diagnostics.CodeAnalysis;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Dropship.Weapon;
using Content.Shared._RMC14.Power;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.Camera;

// we would be using the upstream system for cameras IF IT WAS NOT ABOMINABLE DOGSHIT
public abstract partial class SharedRMCCameraSystem : EntitySystem
{
    [Dependency] private AreaSystem _area = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRMCPowerSystem _power = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly SpriteSpecifier AerialIcon = new SpriteSpecifier.Texture(new("/Textures/Interface/VerbIcons/refresh.svg.192dpi.png"));

    private readonly HashSet<EntProtoId> _refresh = new();

    private readonly Dictionary<string, int> _cameraNames = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);

        SubscribeLocalEvent<RMCCameraComponent, MapInitEvent>(OnCameraMapInit, after: new [] { typeof(AreaSystem), typeof(SharedDropshipWeaponSystem) });
        SubscribeLocalEvent<RMCCameraComponent, ComponentRemove>(OnCameraRemove);
        SubscribeLocalEvent<RMCCameraComponent, EntityTerminatingEvent>(OnCameraTerminating);

        SubscribeLocalEvent<RMCCameraComputerComponent, MapInitEvent>(OnComputerMapInit, after: new [] { typeof(AreaSystem), typeof(SharedDropshipWeaponSystem) });

        SubscribeLocalEvent<RMCCameraAerialComponent, GetVerbsEvent<AlternativeVerb>>(OnAerialGetVerbs);
        SubscribeLocalEvent<RMCCameraAerialComponent, RMCCameraAerialDoAfterEvent>(OnAerialDoAfter);

        SubscribeLocalEvent<RMCCameraWatcherComponent, ComponentRemove>(OnWatcherRemove);
        SubscribeLocalEvent<RMCCameraWatcherComponent, EntityTerminatingEvent>(OnWatcherTerminating);

        Subs.BuiEvents<RMCCameraComputerComponent>(RMCCameraUiKey.Key,
            subs =>
            {
                subs.Event<BoundUIOpenedEvent>(OnComputerBuiOpened);
                subs.Event<BoundUIClosedEvent>(OnComputerBuiClosed);
                subs.Event<RMCCameraWatchBuiMsg>(OnComputerWatchBuiMsg);
                subs.Event<RMCCameraPreviousBuiMsg>(OnComputerPreviousBuiMsg);
                subs.Event<RMCCameraNextBuiMsg>(OnComputerNextBuiMsg);
            });
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _cameraNames.Clear();
    }

    private void OnCameraMapInit(Entity<RMCCameraComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.Id is { } id)
            _refresh.Add(id);

        if (ent.Comp.Rename)
        {
            if (!_area.TryGetArea(ent, out _, out var areaProto))
                return;

            var areaName = areaProto.Name;
            var count = _cameraNames.GetValueOrDefault(areaName) + 1;

            ent.Comp.Rename = false; // Do not run again.
            ent.Comp.NameOverride = $"{areaName} #{count}";
            Dirty(ent);

            _cameraNames[areaName] = count;
        }
        else
        {
            var name = Name(ent);
            if (ent.Comp.NameOverride != null)
                name = ent.Comp.NameOverride;

            var count = _cameraNames.GetValueOrDefault(name) + 1;
            _cameraNames[name] = count;
        }
    }

    private void OnCameraRemove(Entity<RMCCameraComponent> ent, ref ComponentRemove args)
    {
        OnCameraRemoved(ent);
    }

    private void OnCameraTerminating(Entity<RMCCameraComponent> ent, ref EntityTerminatingEvent args)
    {
        OnCameraRemoved(ent);
    }

    private void OnComputerMapInit(Entity<RMCCameraComputerComponent> ent, ref MapInitEvent args)
    {
        RescanCameras(ent);
    }

    private void OnAerialGetVerbs(Entity<RMCCameraAerialComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract)
            return;

        if (HasComp<XenoComponent>(args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("rmc-camera-aerial-verb"),
            Icon = AerialIcon,
            Act = () => StartAdjustingAerial(ent, user),
        });
    }

    private void OnAerialDoAfter(Entity<RMCCameraAerialComponent> ent, ref RMCCameraAerialDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        _popup.PopupClient(Loc.GetString("rmc-camera-aerial-finish", ("target", ent)), ent, args.User);

        // the client only knows about cameras near it so only the server can rescan
        if (_net.IsClient)
            return;

        if (TryComp(ent, out RMCCameraComputerComponent? computer))
            RescanCameras((ent, computer));
    }

    private void OnWatcherRemove(Entity<RMCCameraWatcherComponent> ent, ref ComponentRemove args)
    {
        OnWatcherRemoved(ent);
    }

    private void OnWatcherTerminating(Entity<RMCCameraWatcherComponent> ent, ref EntityTerminatingEvent args)
    {
        OnWatcherRemoved(ent);
    }

    private void OnComputerBuiOpened(Entity<RMCCameraComputerComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (_timing.ApplyingState)
            return;

        var actor = args.Actor;
        ent.Comp.Watchers.Add(actor);
        _power.SetPowerMode(ent.Owner, RMCPowerMode.Active);
        Dirty(ent);

        var watcher = EnsureComp<RMCCameraWatcherComponent>(actor);
        watcher.Computer = null;
        Dirty(actor, watcher);

        Refresh(ent, null);
    }

    private void OnComputerBuiClosed(Entity<RMCCameraComputerComponent> ent, ref BoundUIClosedEvent args)
    {
        if (_timing.ApplyingState)
            return;

        var actor = args.Actor;
        ent.Comp.Watchers.Remove(actor);
        if (ent.Comp.Watchers.Count == 0 && !ent.Comp.StayConnected)
            _power.SetPowerMode(ent.Owner, RMCPowerMode.Idle);
        Dirty(ent);

        RemCompDeferred<RMCCameraWatcherComponent>(actor);
    }

    private void OnComputerWatchBuiMsg(Entity<RMCCameraComputerComponent> ent, ref RMCCameraWatchBuiMsg args)
    {
        if (_timing.ApplyingState)
            return;

        if (!TryGetEntity(args.Camera, out var camera))
            return;

        if (!ent.Comp.CameraIds.Contains(args.Camera))
            return;

        var old = ent.Comp.CurrentCamera;
        ent.Comp.CurrentCamera = camera;
        Refresh(ent, old);
    }

    private void OnComputerPreviousBuiMsg(Entity<RMCCameraComputerComponent> ent, ref RMCCameraPreviousBuiMsg args)
    {
        var old = ent.Comp.CurrentCamera;
        var index = 0;
        if (old != null &&
            TryGetNetEntity(old, out var netCamera))
        {
            index = ent.Comp.CameraIds.IndexOf(netCamera.Value) - 1;
            if (index < 0 || index >= ent.Comp.CameraIds.Count)
                index = ent.Comp.CameraIds.Count - 1;
        }

        if (index >= 0 &&
            index < ent.Comp.CameraIds.Count &&
            TryGetEntity(ent.Comp.CameraIds[index], out var camera))
        {
            ent.Comp.CurrentCamera = camera;
        }

        Refresh(ent, old);
    }

    private void OnComputerNextBuiMsg(Entity<RMCCameraComputerComponent> ent, ref RMCCameraNextBuiMsg args)
    {
        var old = ent.Comp.CurrentCamera;
        var index = 0;
        if (old != null &&
            TryGetNetEntity(old, out var netCamera))
        {
            index = ent.Comp.CameraIds.IndexOf(netCamera.Value) + 1;
            if (index < 0 || index >= ent.Comp.CameraIds.Count)
                index = 0;
        }

        if (index >= 0 &&
            index < ent.Comp.CameraIds.Count &&
            TryGetEntity(ent.Comp.CameraIds[index], out var camera))
        {
            ent.Comp.CurrentCamera = camera;
        }

        Refresh(ent, old);
    }

    protected virtual void Refresh(Entity<RMCCameraComputerComponent> ent, EntityUid? old)
    {
        Dirty(ent);
    }

    protected virtual void OnWatcherRemoved(Entity<RMCCameraWatcherComponent> watcher)
    {
        if (TryComp(watcher.Comp.Computer, out RMCCameraComputerComponent? computer))
        {
            computer.Watchers.Remove(watcher);
            if (computer.Watchers.Count == 0 && !computer.StayConnected)
                _power.SetPowerMode(watcher.Comp.Computer.Value, RMCPowerMode.Idle);
            Dirty(watcher.Comp.Computer.Value, computer);
        }
    }

    public bool GetComputerCameraName(Entity<RMCCameraComputerComponent> computer, EntityUid camera, [NotNullWhen(true)] out string? name)
    {
        var index = computer.Comp.CameraIds.IndexOf(GetNetEntity(camera));
        if (index < 0)
        {
            name = default;
            return false;
        }

        name = computer.Comp.CameraNames[index];
        return true;
    }

    private void OnCameraRemoved(Entity<RMCCameraComponent> camera)
    {
        var netCamera = GetNetEntity(camera);
        var computers = EntityQueryEnumerator<RMCCameraComputerComponent>();
        while (computers.MoveNext(out var uid, out var comp))
        {
            foreach (var protoId in comp.ProtoIds)
            {
                if (protoId != camera.Comp.Id || TerminatingOrDeleted(uid))
                    continue;

                var index = comp.CameraIds.IndexOf(netCamera);
                if (index >= 0)
                {
                    comp.CameraIds.RemoveAt(index);
                    comp.CameraNames.RemoveAt(index);
                }

                if (comp.CurrentCamera == camera)
                {
                    comp.CurrentCamera = null;
                    Refresh((uid, comp), camera);
                    continue;
                }

                Dirty(uid, comp);
            }
        }
    }

    private void StartAdjustingAerial(Entity<RMCCameraAerialComponent> ent, EntityUid user)
    {
        var ev = new RMCCameraAerialDoAfterEvent();
        var doAfter = new DoAfterArgs(EntityManager, user, ent.Comp.Delay, ev, ent, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        _popup.PopupPredicted(
            Loc.GetString("rmc-camera-aerial-start-self", ("target", ent)),
            Loc.GetString("rmc-camera-aerial-start-others", ("user", user), ("target", ent)),
            ent,
            user);
    }

    private void RescanCameras(Entity<RMCCameraComputerComponent> ent)
    {
        ent.Comp.CameraIds.Clear();
        ent.Comp.CameraNames.Clear();

        var query = EntityQueryEnumerator<RMCCameraComponent>();
        while (query.MoveNext(out var uid, out var camera))
        {
            foreach (var protoId in ent.Comp.ProtoIds)
            {
                if (camera.Id != protoId)
                    continue;

                ent.Comp.CameraIds.Add(GetNetEntity(uid));

                var name = Name(uid);
                if (camera.NameOverride != null)
                    name = camera.NameOverride;

                ent.Comp.CameraNames.Add(name);
            }
        }

        Dirty(ent);
    }

    public void AddProtoId(RMCCameraComputerComponent computer, EntProtoId protoId)
    {
        computer.ProtoIds.Add(protoId);
    }

    public void RemoveProtoId(RMCCameraComputerComponent computer, EntProtoId protoId)
    {
        computer.ProtoIds.Remove(protoId);

        var cameraQuery = EntityQueryEnumerator<RMCCameraComponent>();
        while (cameraQuery.MoveNext(out var uid, out var camera))
        {
            if (camera.Id != protoId)
                continue;

            computer.CameraIds.Remove(GetNetEntity(uid));

            var name = Name(uid);
            if (camera.NameOverride != null)
                name = camera.NameOverride;

            computer.CameraNames.Remove(name);
        }
    }

    public void RefreshCameras(EntProtoId protoId)
    {
        _refresh.Add(protoId);
    }
    public override void Update(float frameTime)
    {
        if (_refresh.Count == 0)
            return;

        if (_net.IsClient)
        {
            _refresh.Clear();
            return;
        }

        var monitors = new HashSet<Entity<RMCCameraComputerComponent>>();
        foreach (var refresh in _refresh)
        {
            monitors.Clear();
            var monitorQuery = EntityQueryEnumerator<RMCCameraComputerComponent>();
            while (monitorQuery.MoveNext(out var uid, out var computer))
            {
                foreach (var protoId in computer.ProtoIds)
                {
                    if (protoId == refresh)
                        monitors.Add((uid, computer));
                }
            }

            if (monitors.Count == 0)
                continue;

            // TODO RMC14 consistent ordering
            var cameraIds = new List<NetEntity>();
            var cameraNames = new List<string>();
            var cameraQuery = EntityQueryEnumerator<RMCCameraComponent>();
            while (cameraQuery.MoveNext(out var uid, out var camera))
            {
                if (camera.Id != refresh)
                    continue;

                cameraIds.Add(GetNetEntity(uid));

                var name = Name(uid);
                if (camera.NameOverride != null)
                    name = camera.NameOverride;

                cameraNames.Add(name);
            }

            foreach (var monitor in monitors)
            {
                foreach (var camera in cameraIds)
                {
                    if (monitor.Comp.CameraIds.Contains(camera))
                        continue;

                    monitor.Comp.CameraIds.Add(camera);
                }

                foreach (var name in cameraNames)
                {
                    if (monitor.Comp.CameraNames.Contains(name))
                        continue;

                    monitor.Comp.CameraNames.Add(name);
                }
                Dirty(monitor);
            }
        }

        _refresh.Clear();
    }
}
