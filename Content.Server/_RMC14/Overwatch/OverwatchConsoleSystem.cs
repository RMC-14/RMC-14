using System.Numerics;
using Content.Server.Chat.Systems;
using Content.Shared._RMC14.Communications;
using Content.Shared._RMC14.Cryostorage;
using Content.Shared._RMC14.Overwatch;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Xenonids.Watch;
using Robust.Server.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.Overwatch;

public sealed partial class OverwatchConsoleSystem : SharedOverwatchConsoleSystem
{
    [Dependency] private CommunicationsTowerSystem _communicationsTower = default!;
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private ViewSubscriberSystem _viewSubscriber = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ExpandICChatRecipientsEvent>(OnExpandRecipients);

        SubscribeLocalEvent<TransformComponent, EnteredCryostorageEvent>(OnEnteredCryostorage);
        SubscribeLocalEvent<OverwatchCameraComponent, ComponentRemove>(OnWatchedRemove);
        SubscribeLocalEvent<OverwatchCameraComponent, EntityTerminatingEvent>(OnWatchedRemove);
        SubscribeLocalEvent<OverwatchCameraComponent, RMCOverwatchTripodSquadChangedEvent>(OnWatchedSquadChanged);
        SubscribeLocalEvent<OverwatchWatchingComponent, ComponentRemove>(OnWatchingRemove);
        SubscribeLocalEvent<OverwatchWatchingComponent, EntityTerminatingEvent>(OnWatchingRemove);
        SubscribeLocalEvent<OverwatchWatchingComponent, PlayerDetachedEvent>(OnPlayerDetached);
    }

    private void OnExpandRecipients(ExpandICChatRecipientsEvent ev)
    {
        foreach (var session in Player.Sessions)
        {
            if (session.AttachedEntity is not { } ent)
                continue;

            TryComp(ent, out OverwatchWatchingComponent? overwatch);
            TryComp(ent, out XenoWatchingComponent? xenoWatch);

            if (overwatch == null && xenoWatch == null)
                continue;

            var watched = overwatch?.Watching ?? xenoWatch?.Watching;

            if (watched is not { } target)
                continue;

            var targetCoordinates = TransformSystem.GetMoverCoordinates(target);
            var targetMap = TransformSystem.GetMap(targetCoordinates);
            if (overwatch != null && HasComp<RMCPlanetComponent>(targetMap) && targetMap != TransformSystem.GetMap(ent))
            {
                if (!_communicationsTower.CanTransmit())
                    continue;
            }

            if (!targetCoordinates.TryDistance(EntityManager, Transform(ev.Source).Coordinates, out var distance))
                continue;

            if (distance > ev.VoiceRange)
                continue;

            if (!ev.Recipients.ContainsKey(session))
                ev.Recipients.Add(session, new ChatSystem.ICChatRecipientData(distance, false, true));
        }
    }

    private void OnEnteredCryostorage(Entity<TransformComponent> ent, ref EnteredCryostorageEvent args)
    {
        if (TryComp(ent, out OverwatchDataComponent? data))
            data.Marine = null;

        var watchers = AllEntityQuery<OverwatchWatchingComponent>();
        while (watchers.MoveNext(out var actor, out var watching))
        {
            if (watching.Watching is { } camera && TransformSystem.ContainsEntity(ent.Owner, camera))
                RemoveWatcher(actor);
        }
    }

    private void OnWatchedRemove<T>(Entity<OverwatchCameraComponent> ent, ref T args)
    {
        RemoveWatchers(ent);
    }

    private void OnWatchedSquadChanged(
        Entity<OverwatchCameraComponent> ent,
        ref RMCOverwatchTripodSquadChangedEvent args)
    {
        RemoveWatchers(ent);
        ent.Comp.Watching.Clear();
        Dirty(ent);
    }

    private void RemoveWatchers(Entity<OverwatchCameraComponent> ent)
    {
        foreach (var watching in new List<EntityUid>(ent.Comp.Watching))
        {
            if (TerminatingOrDeleted(watching))
                continue;

            RemoveWatcher(watching);
        }
    }

    private void OnWatchingRemove<T>(Entity<OverwatchWatchingComponent> ent, ref T args)
    {
        RemoveWatcher(ent, removeComponent: false);
    }

    private void OnPlayerDetached(Entity<OverwatchWatchingComponent> ent, ref PlayerDetachedEvent args)
    {
        RemoveWatcher(ent);
    }

    protected override void Watch(Entity<ActorComponent?, EyeComponent?> watcher, Entity<OverwatchCameraComponent?> toWatch)
    {
        if (watcher.Owner == toWatch.Owner ||
            !Resolve(watcher, ref watcher.Comp1, ref watcher.Comp2) ||
            !Resolve(toWatch, ref toWatch.Comp, false) ||
            TerminatingOrDeleted(toWatch))
        {
            return;
        }

        var session = watcher.Comp1.PlayerSession;
        RemoveWatcher(watcher, removeComponent: false);
        _eye.SetTarget(watcher, toWatch, watcher);

        var watching = EnsureComp<OverwatchWatchingComponent>(watcher);
        watching.Watching = toWatch;
        watching.WatchingSession = session;

        var viewer = SpawnAttachedTo(null, new EntityCoordinates(toWatch, Vector2.Zero));
        var viewerEye = EnsureComp<EyeComponent>(viewer);
        _eye.SetPvsScale((viewer, viewerEye), OverwatchWatchingComponent.ZoomAmount);
        _eye.SetOffset(viewer, watcher.Comp2.Offset, viewerEye);
        _viewSubscriber.AddViewSubscriber(viewer, session);
        watching.Viewer = viewer;

        toWatch.Comp.Watching.Add(watcher);
        Dirty(toWatch.Owner, toWatch.Comp);
        Dirty(watcher.Owner, watching);
    }

    protected override void SetViewerOffset(EntityUid watcher, Vector2 offset)
    {
        if (TryComp(watcher, out OverwatchWatchingComponent? watching) && watching.Viewer is { } viewer)
            _eye.SetOffset(viewer, offset);
    }

    protected override void Unwatch(Entity<EyeComponent?> watcher, ICommonSession player)
    {
        base.Unwatch(watcher, player);
        RemoveWatcher(watcher);
    }

    private void RemoveWatcher(EntityUid actor, bool removeComponent = true)
    {
        if (!TryComp(actor, out OverwatchWatchingComponent? watching) ||
            watching.Watching is not { } target)
        {
            return;
        }

        watching.Watching = null;
        if (TryComp(target, out OverwatchCameraComponent? camera) && camera.Watching.Remove(actor))
            Dirty(target, camera);

        if (TryComp(actor, out EyeComponent? eye) && eye.Target == target)
        {
            _eye.SetOffset(actor, Vector2.Zero, eye);
            _eye.SetTarget(actor, null, eye);
        }

        if (watching.Viewer is { } viewer)
        {
            if (watching.WatchingSession is { } session)
                _viewSubscriber.RemoveViewSubscriber(viewer, session);

            if (!TerminatingOrDeleted(viewer))
                QueueDel(viewer);

            watching.Viewer = null;
        }

        watching.WatchingSession = null;

        if (removeComponent)
            RemComp<OverwatchWatchingComponent>(actor);
    }
}
