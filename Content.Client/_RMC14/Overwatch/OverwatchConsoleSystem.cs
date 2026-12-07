using System.Numerics;
using Content.Client._RMC14.TacticalMap;
using Content.Shared._RMC14.Overwatch;
using Robust.Client.Audio;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.Input.Binding;
using Robust.Client.Input;
using Robust.Shared.Map;
using Content.Client.Movement.Components;
using Content.Shared._RMC14.Input;
using Content.Shared._RMC14.Pulling;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;

namespace Content.Client._RMC14.Overwatch;

public sealed partial class OverwatchConsoleSystem : SharedOverwatchConsoleSystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private TacticalMapSystem _tacticalMap = default!;
    [Dependency] private IInputManager _input = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly List<(Entity<AudioComponent, OverwatchRelayedSoundComponent> Audio, EntityCoordinates Position)> _toRelay = new();

    private Vector2? _overwatchTargetOffset = null;
    private readonly Vector2 _offsetLimit = new(OverwatchWatchingComponent.OffsetAmount, OverwatchWatchingComponent.OffsetAmount);
    private EntityUid? _overwatchActor = null;
    private OverwatchDirection? _pendingOffsetDirection = null;
    private ContentEyeComponent? _eyeComp = null;
    private Vector2? _cachedZoom = null;
    private readonly float _offsetAmount = OverwatchWatchingComponent.OffsetAmount;
    private readonly float _zoomAmount = OverwatchWatchingComponent.ZoomAmount;
    private string? _previousContext;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<OverwatchConsoleComponent, AfterAutoHandleStateEvent>(OnOverwatchAfterState);

        SubscribeLocalEvent<OverwatchCameraAdjustOffsetMsg>(OnCameraAdjustOffset);
        SubscribeLocalEvent<OverwatchRelayedSoundComponent, ComponentRemove>(OnRelayedRemove);
        SubscribeLocalEvent<OverwatchRelayedSoundComponent, EntityTerminatingEvent>(OnRelayedRemove);
        SubscribeLocalEvent<OverwatchWatchingComponent, ComponentStartup>(OnStartWatching);
        SubscribeLocalEvent<OverwatchWatchingComponent, ComponentShutdown>(OnStopWatching);

        CommandBinds.Builder
        .Bind(CMKeyFunctions.RMCCameraAdjustNorth,
            InputCmdHandler.FromDelegate(session =>
            {
                if (_player.LocalEntity != null)
                    RequestCameraOffset(OverwatchDirection.North);
            }, handle: true))
        .Bind(CMKeyFunctions.RMCCameraAdjustWest,
            InputCmdHandler.FromDelegate(session =>
            {
                if (_player.LocalEntity != null)
                    RequestCameraOffset(OverwatchDirection.West);
            }, handle: true))
        .Bind(CMKeyFunctions.RMCCameraAdjustSouth,
            InputCmdHandler.FromDelegate(session =>
            {
                if (_player.LocalEntity != null)
                    RequestCameraOffset(OverwatchDirection.South);
            }, handle: true))
        .Bind(CMKeyFunctions.RMCCameraAdjustEast,
            InputCmdHandler.FromDelegate(session =>
            {
                if (_player.LocalEntity != null)
                    RequestCameraOffset(OverwatchDirection.East);
            }, handle: true))
        .Bind(CMKeyFunctions.RMCCameraReset,
            InputCmdHandler.FromDelegate(session =>
            {
                if (_player.LocalEntity != null)
                    RequestCameraOffset(OverwatchDirection.Reset);
            }, handle: true))
        .Register<OverwatchConsoleSystem>();
    }

    private void OnOverwatchAfterState(Entity<OverwatchConsoleComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        try
        {
            _tacticalMap.InvalidateViews();
            if (!TryComp(ent, out UserInterfaceComponent? ui))
                return;

            foreach (var bui in ui.ClientOpenInterfaces.Values)
            {
                if (bui is OverwatchConsoleBui overwatchUi)
                    overwatchUi.Refresh();
            }
        }
        catch (Exception e)
        {
            Log.Error($"Error refreshing {nameof(OverwatchConsoleBui)}\n{e}");
        }
    }

    protected override void OnBUIClosed(Entity<OverwatchConsoleComponent> ent, ref BoundUIClosedEvent args)
    {
        if (args.UiKey is not OverwatchConsoleUI.Key ||
            _player.LocalEntity is not { } local || args.Actor != local ||
            _player.LocalSession is not { } session)
        {
            return;
        }

        // Reset camera zoom/offset if pulled away from the overwatch console
        if (HasComp<BeingPulledComponent>(local))
            Unwatch(local, session);
    }

    private void SetOverwatchContext(EntityUid watcher)
    {
        if (_player.LocalEntity != watcher)
            return;

        var contexts = _input?.Contexts;
        if (contexts == null || !contexts.Exists("overwatch"))
            return;

        _previousContext = contexts.ActiveContext?.Name;
        contexts.SetActiveContext("overwatch");
    }

    private void RestorePreviousContext(EntityUid watcher)
    {
        if (_player.LocalEntity != watcher || _input?.Contexts is not { } contexts)
            return;

        if (!string.IsNullOrEmpty(_previousContext) && contexts.Exists(_previousContext))
            contexts.SetActiveContext(_previousContext);
        else if (contexts.Exists("human"))
            contexts.SetActiveContext("human");

        _previousContext = null;
    }

    private void OnStartWatching(Entity<OverwatchWatchingComponent> ent, ref ComponentStartup args)
    {
        if (_player.LocalEntity != ent.Owner)
            return;

        SetOverwatchContext(ent.Owner);
    }

    private void OnStopWatching(Entity<OverwatchWatchingComponent> ent, ref ComponentShutdown args)
    {
        if (_player.LocalEntity != ent.Owner)
            return;

        RestorePreviousContext(ent.Owner);
    }

    protected override void Watch(Entity<ActorComponent?, EyeComponent?> watcher, Entity<OverwatchCameraComponent?> toWatch)
    {
        base.Watch(watcher, toWatch);
    }

    protected override void Unwatch(Entity<EyeComponent?> watcher, ICommonSession player)
    {
        ResetOverwatchOffset();
        base.Unwatch(watcher, player);
    }

    private void OnRelayedRemove<T>(Entity<OverwatchRelayedSoundComponent> ent, ref T args)
    {
        TryDeleteRelayed(ent.Comp.Relay);
    }

    private void TryDeleteRelayed(EntityUid? relay)
    {
        if (relay == null)
            return;

        if (IsClientSide(relay.Value))
            QueueDel(relay);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_player.LocalEntity is not { } player ||
            !HasComp<OverwatchWatchingComponent>(player) ||
            !TryComp(player, out TransformComponent? playerTransform))
        {
            ResetOverwatchOffset();
            var relayQuery = AllEntityQuery<OverwatchRelayedSoundComponent>();
            while (relayQuery.MoveNext(out var uid, out var relay))
            {
                TryDeleteRelayed(relay.Relay);
                RemCompDeferred<OverwatchRelayedSoundComponent>(uid);
            }

            return;
        }

        if (_overwatchActor != player)
        {
            _overwatchActor = player;
            if (TryComp(player, out ContentEyeComponent? eyeComp))
            {
                _cachedZoom = eyeComp.TargetZoom;
            }
            else
            {
                _cachedZoom = SharedContentEyeSystem.DefaultZoom;
            }
            TryComp(player, out _eyeComp);
        }
        _toRelay.Clear();

        var eyePosition = _eye.CurrentEye.Position;
        var playerCoords = playerTransform.Coordinates;
        var query = AllEntityQuery<AudioComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var audio, out var xform))
        {
            var audioCoords = xform.Coordinates;
            if (!audioCoords.TryDelta(EntityManager, _transform, playerCoords, out var delta))
                continue;

            if (eyePosition.MapId == xform.MapID &&
                delta.LengthSquared() <= audio.MaxDistance * audio.MaxDistance)
            {
                RemCompDeferred<OverwatchRelayedSoundComponent>(uid);
                continue;
            }

            var position = eyePosition.Offset(delta);
            var relayed = EnsureComp<OverwatchRelayedSoundComponent>(uid);
            if (relayed.Relay != null && !TerminatingOrDeleted(relayed.Relay))
            {
                _transform.SetMapCoordinates(relayed.Relay.Value, position);
                continue;
            }

            var entityPosition = _transform.ToCoordinates(position);
            _toRelay.Add(((uid, audio, relayed), entityPosition));
        }

        foreach (var (audio, coordinates) in _toRelay)
        {
            var relayedAudio = _audio.PlayStatic(
                new SoundPathSpecifier(audio.Comp1.FileName),
                player,
                coordinates,
                audio.Comp1.Params
            );

            if (relayedAudio is not { Entity: var relayedAudioEnt })
                continue;

            _audio.SetPlaybackPosition(relayedAudioEnt, audio.Comp1.PlaybackPosition);
            audio.Comp2.Relay = relayedAudioEnt;
        }

        if (_overwatchActor is { } actor)
        {
            var comp = EnsureComp<EyeCursorOffsetComponent>(actor);
            // Disable mouse offset logic to stop the eye from panning towards the mouse
            comp.DisableMouseOffset = true;
            comp.TargetPosition = _overwatchTargetOffset ?? Vector2.Zero;
            comp.CurrentPosition = comp.TargetPosition;
            Dirty(actor, comp);

            // Only override the watcher's zoom amount if offset is active
            var eyeSystem = EntitySystem.Get<SharedContentEyeSystem>();
            var targetZoom = _eyeComp?.TargetZoom ?? SharedContentEyeSystem.DefaultZoom;

            var zoom = (comp.CurrentPosition != Vector2.Zero) ? new Vector2(_zoomAmount, _zoomAmount) : targetZoom;
            eyeSystem.SetZoom(actor, zoom, ignoreLimits: true, eye: _eyeComp);

            if (_pendingOffsetDirection != null && comp.CurrentPosition == Vector2.Zero)
            {
                var netEntity = GetNetEntity(actor);
                OnCameraAdjustOffset(new OverwatchCameraAdjustOffsetMsg(netEntity, _pendingOffsetDirection.Value));
                _pendingOffsetDirection = null;
            }
        }
    }

    private void OnCameraAdjustOffset(OverwatchCameraAdjustOffsetMsg msg)
    {
        if (!TryGetEntity(msg.Actor, out var actorUid) || _overwatchActor != actorUid)
            return;

        Vector2 offsetDelta = msg.Direction switch
        {
            OverwatchDirection.North => new Vector2(0, _offsetAmount),
            OverwatchDirection.South => new Vector2(0, -_offsetAmount),
            OverwatchDirection.East => new Vector2(_offsetAmount, 0),
            OverwatchDirection.West => new Vector2(-_offsetAmount, 0),
            _ => Vector2.Zero
        };

        // If there's no offset, return zoom back to default
        if (offsetDelta == Vector2.Zero)
        {
            _overwatchTargetOffset = Vector2.Zero;
            var comp = EnsureComp<EyeCursorOffsetComponent>(_overwatchActor.Value);
            comp.CurrentPosition = Vector2.Zero;
            comp.TargetPosition = Vector2.Zero;
            Dirty(_overwatchActor.Value, comp);
            var eyeSystem = EntitySystem.Get<SharedContentEyeSystem>();
            if (_overwatchActor is { } actor)
            {
                if (_eyeComp == null)
                    TryComp(actor, out _eyeComp);

                var zoom = _cachedZoom ?? _eyeComp?.TargetZoom ?? SharedContentEyeSystem.DefaultZoom;
                eyeSystem.SetZoom(actor, zoom, ignoreLimits: true, eye: _eyeComp);
            }
            return;
        }
        _overwatchTargetOffset = offsetDelta;

        var clamped = new Vector2(
            Math.Clamp(_overwatchTargetOffset.Value.X, -_offsetLimit.X, _offsetLimit.X),
            Math.Clamp(_overwatchTargetOffset.Value.Y, -_offsetLimit.Y, _offsetLimit.Y)
        );
        _overwatchTargetOffset = clamped;

        if (_overwatchActor != null)
        {
            var comp = EnsureComp<EyeCursorOffsetComponent>(_overwatchActor.Value);
            Dirty(_overwatchActor.Value, comp);
            var eyeSystem = EntitySystem.Get<SharedContentEyeSystem>();
            if (_player.LocalEntity != null && TryComp(_player.LocalEntity.Value, out ContentEyeComponent? eyeComp))
                eyeSystem.SetZoom(_player.LocalEntity.Value, new Vector2(_zoomAmount, _zoomAmount), ignoreLimits: true, eye: eyeComp);
        }
    }

    // Applies offset from UI controls immediately, makes the zoom transition smoother
    public void ApplyCameraOffset(NetEntity actorNetEntity, OverwatchDirection direction)
    {
        OnCameraAdjustOffset(new OverwatchCameraAdjustOffsetMsg(actorNetEntity, direction));
    }

    public void RequestCameraOffset(OverwatchDirection direction)
    {
        if (_player.LocalEntity is not { } player)
            return;

        var netEntity = GetNetEntity(player);
        OnCameraAdjustOffset(new OverwatchCameraAdjustOffsetMsg(netEntity, direction));
        RaiseNetworkEvent(new OverwatchCameraAdjustOffsetEvent(netEntity, direction));
    }

    private void ResetOverwatchOffset()
    {
        if (_overwatchActor == null)
            return;

        if (TerminatingOrDeleted(_overwatchActor.Value))
        {
            _overwatchTargetOffset = null;
            _overwatchActor = null;
            _eyeComp = null;
            _cachedZoom = null;
            return;
        }

        var comp = EnsureComp<EyeCursorOffsetComponent>(_overwatchActor.Value);
        comp.CurrentPosition = Vector2.Zero;
        comp.TargetPosition = Vector2.Zero;
        comp.DisableMouseOffset = true;
        Dirty(_overwatchActor.Value, comp);
        var eyeSystem = EntitySystem.Get<SharedContentEyeSystem>();

        if (_cachedZoom != null && _overwatchActor is { } actorUid)
        {
            if (TryComp(actorUid, out ContentEyeComponent? eyeComp))
            {
                eyeSystem.SetZoom(actorUid, _cachedZoom.Value, ignoreLimits: true, eye: eyeComp);
            }
            else if (_player.LocalEntity is { } local && TryComp(local, out ContentEyeComponent? localEye))
            {
                eyeSystem.SetZoom(local, _cachedZoom.Value, ignoreLimits: true, eye: localEye);
            }
        }

        _overwatchTargetOffset = null;
        _overwatchActor = null;
        _eyeComp = null;
        _cachedZoom = null;
    }
}
