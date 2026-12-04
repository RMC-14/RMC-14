using Content.Shared._RMC14.TacticalMap;
using Content.Shared._RMC14.Xenonids.Eye;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Chat;
using Content.Shared.Movement.Events;
using Content.Shared.Popups;
using Robust.Shared.Network;
using Robust.Shared.Player;

namespace Content.Shared._RMC14.Xenonids.Watch;

public abstract class SharedXenoWatchSystem : EntitySystem
{
    [Dependency] private readonly SharedEyeSystem _eye = default!;
    [Dependency] private readonly SharedXenoHiveSystem _hive = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly ISharedPlayerManager _player = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<XenoComponent, XenoWatchActionEvent>(OnXenoWatchAction);
        SubscribeLocalEvent<XenoComponent, TacticalMapBlipActivatedEvent>(OnTacticalMapBlipActivated);
        SubscribeLocalEvent<XenoWatchingComponent, MoveInputEvent>(OnXenoMoveInput);
        SubscribeLocalEvent<XenoComponent, ClickEntityLinkEvent>(OnXenoClickEntityLink);

        Subs.BuiEvents<XenoComponent>(XenoWatchUIKey.Key,
            subs =>
            {
                subs.Event<XenoWatchBuiMsg>(OnXenoWatchBui);
            });
    }

    private void OnTacticalMapBlipActivated(Entity<XenoComponent> xeno, ref TacticalMapBlipActivatedEvent args)
    {
        if (args.Handled || args.Actor != xeno.Owner || !HasComp<XenoComponent>(args.Target))
            return;

        args.Handled = true;
        if (!args.Live)
        {
            _popup.PopupCursor("You need a live tactical map to watch a sister from it.", xeno, PopupType.MediumCaution);
            return;
        }

        Watch(xeno.Owner, args.Target);
    }

    private void OnXenoMoveInput(Entity<XenoWatchingComponent> xeno, ref MoveInputEvent args)
    {
        if (!args.HasDirectionalMovement)
            return;

        if (_net.IsClient && _player.LocalEntity == xeno.Owner && _player.LocalSession != null)
            Unwatch(xeno.Owner, _player.LocalSession);
        else if (TryComp(xeno, out ActorComponent? actor))
            Unwatch(xeno.Owner, actor.PlayerSession);
        else if (TryComp(xeno, out QueenEyeComponent? eye) && TryComp(eye.Queen, out ActorComponent? eyeActor))
            Unwatch(xeno.Owner, eyeActor.PlayerSession);
    }

    private void OnXenoClickEntityLink(Entity<XenoComponent> xeno, ref ClickEntityLinkEvent args)
    {
        if (args.Handled || args.Target == xeno.Owner)
            return;

        if (Exists(args.Target) &&
            (!HasComp<XenoComponent>(args.Target) || !_hive.FromSameHive(xeno.Owner, args.Target)))
        {
            return;
        }

        args.Handled = true;
        if (args.Pure || _net.IsClient)
            return;

        if (TryGetWatched(xeno.Owner, out var watched) &&
            watched == args.Target &&
            TryComp(xeno, out ActorComponent? actor))
        {
            Unwatch(xeno.Owner, actor.PlayerSession);
            return;
        }

        Watch(xeno.Owner, args.Target);
    }

    private void OnXenoWatchBui(Entity<XenoComponent> xeno, ref XenoWatchBuiMsg args)
    {
        if (!TryGetEntity(args.Target, out var target))
            return;

        Watch(xeno.Owner, target.Value);
    }

    protected virtual void OnXenoWatchAction(Entity<XenoComponent> ent, ref XenoWatchActionEvent args)
    {
    }

    public virtual void Watch(Entity<HiveMemberComponent?, ActorComponent?, EyeComponent?> watcher, Entity<HiveMemberComponent?> toWatch)
    {
        // TODO RMC14 check same hive?
        var watching = EnsureComp<XenoWatchingComponent>(watcher);
        watching.Watching = toWatch;
        Dirty(watcher, watching);

        var watched = EnsureComp<XenoWatchedComponent>(toWatch);
        watched.Watching.Add(watcher);
        Dirty(toWatch, watched);

        var ev = new XenoWatchEvent(toWatch);
        RaiseLocalEvent(watcher, ref ev);
    }

    public virtual void Unwatch(Entity<EyeComponent?> watcher, ICommonSession player)
    {
        if (!Resolve(watcher, ref watcher.Comp))
            return;

        _eye.SetTarget(watcher, null, watcher);
        var ev = new XenoUnwatchEvent();
        RaiseLocalEvent(watcher, ref ev);
    }

    public bool TryGetWatched(Entity<XenoWatchingComponent?> watching, out EntityUid watched)
    {
        if (!Resolve(watching, ref watching.Comp, false) ||
            watching.Comp.Watching == null)
        {
            watched = default;
            return false;
        }

        watched = watching.Comp.Watching.Value;
        return true;
    }

    public void SetWatching(Entity<XenoWatchingComponent?> watching, EntityUid target)
    {
        watching.Comp = EnsureComp<XenoWatchingComponent>(watching);
        watching.Comp.Watching = target;
        Dirty(watching);
    }
}
