using System.Numerics;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._RMC14.Explosion;
using Content.Shared._RMC14.Repairable;
using Content.Shared._RMC14.Sprite;
using Content.Shared.Construction;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Explosion.Components;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Sprite;
using Content.Shared.Temperature;
using Content.Shared.Trigger;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Maths;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Server._RMC14.Explosion;

/// Configures and tracks the motion and effects of a firework.
[RegisterComponent]
public sealed partial class RMCFireworkMotionComponent : Component
{
    /// Time before firework shoots (seconds).
    [DataField] public float PrimingDelay;

    /// Normal firework flight time (seconds).
    [DataField] public float FlightDuration;

    /// Normal firework sprite fade time (seconds).
    [DataField] public float FadeDuration;

    /// Max speed.
    [DataField] public float MaxForwardSpeed;

    /// Acceleration (per second).
    [DataField] public float ForwardAcceleration;

    /// Min turn speed (for Admeme only).
    [DataField] public float MinTurnSpeed;

    /// Max turn speed.
    [DataField] public float MaxTurnSpeed;

    /// Normal firework steering response.
    [DataField] public float TurnResponse;

    /// Min seconds between rocket turns (for Admeme only).
    [DataField] public float TurnChangeMinDelay;

    /// Max seconds between rocket turns (for Admeme only).
    [DataField] public float TurnChangeMaxDelay;

    /// Max normal firework heading deviation from north (degrees).
    [DataField] public float TargetDirectionDeviation;

    /// Max point-light offset after the normal firework fades.
    [DataField] public float FrozenVisualWobbleAmplitude;

    /// Interval seconds between point-light(firework glow) offset updates.
    [DataField] public float VisualWobbleInterval;

    /// Frequency multiplier for point-light(firework glow) wobble.
    [DataField] public float VisualWobbleFrequency;

    /// Multiplier for the vertical point-light(firework glow) wobble frequency.
    [DataField] public float VisualWobbleVerticalFrequencyMultiplier;

    /// Local offset of the welding effect(firework sparks) from the firework.
    [DataField] public Vector2 WeldEffectOffset;

    /// Burst light lifetime (seconds).
    [DataField] public float BurstLightDuration;

    /// Burst light radius.
    [DataField] public float BurstLightRadius;

    /// Burst light energy.
    [DataField] public float BurstLightEnergy;

    /// Chance that an admeme firework misfires instead of exploding.
    [DataField] public float MisfireChance;

    /// Chance that a misfired admeme firework becomes reusable.
    [DataField] public float ReuseChance;

    /// Min delayed-explosion time (seconds).
    [DataField] public float MinDelayedExplosion;

    /// Max delayed-explosion time (seconds).
    [DataField] public float MaxDelayedExplosion;

    public bool Primed;
    public bool LaunchSoundPlayed;
    public TimeSpan? DelayedExplosionAt;
    public TimeSpan? MisfireStopEndsAt;

    /// Whether this is the normal firework's self-launched flight mode.
    [DataField]
    public bool LaunchOnIgnition;
    public TimeSpan MotionStartsAt;
    public TimeSpan FlightEndsAt;
    public float CurrentSpeed;
    public TimeSpan NextTurnChange;
    public TimeSpan NextVisualWobble;
    public Vector2 TargetDirection = Vector2.UnitY;
}

/// Runs normal and admeme firework behavior.
public sealed partial class RMCFireworkSystem : EntitySystem
{
    private static readonly SoundSpecifier FuseSound =
        new SoundCollectionSpecifier("RMCFireworkFuse", AudioParams.Default.WithVariation(0.05f));
    private static readonly SoundSpecifier LaunchSound =
        new SoundCollectionSpecifier(
            "RMCFireworkLaunch",
            AudioParams.Default.WithPitchScale(1.3f).WithVariation(0.2f));
    private static readonly SoundSpecifier ExplosionSound =
        new SoundCollectionSpecifier("RMCFireworkExplosion", AudioParams.Default.WithVariation(0.05f));
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPointLightSystem _pointLight = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedRMCExplosionSystem _rmcExplosion = default!;
    [Dependency] private SharedRMCSpriteSystem _rmcSprite = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private TriggerSystem _trigger = default!;
    [Dependency] private RMCWeldEffectSystem _weldEffect = default!;

    /// <inheritdoc />
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RMCFireworkMotionComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<RMCFireworkMotionComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<RMCFireworkMotionComponent, RMCActiveTimerTriggerEvent>(OnPrimed);
        SubscribeLocalEvent<RMCFireworkMotionComponent, BeforeTriggerEvent>(OnBeforeTrigger);
        SubscribeLocalEvent<RMCFireworkMotionComponent, StartCollideEvent>(OnCollide);
        SubscribeLocalEvent<RMCFireworkMotionComponent, CMExplosiveTriggeredEvent>(OnExploded);
    }

    /// <inheritdoc />
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<RMCFireworkMotionComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var motion, out var physics))
        {
            if (motion.DelayedExplosionAt is { } delayedExplosionAt &&
                _timing.CurTime >= delayedExplosionAt)
            {
                _trigger.Trigger(uid);
                continue;
            }

            if (motion.MisfireStopEndsAt is { } misfireStopEndsAt)
            {
                if (_timing.CurTime >= misfireStopEndsAt)
                {
                    motion.MisfireStopEndsAt = null;
                    _physics.SetLinearVelocity(uid, Vector2.Zero, body: physics);
                    _physics.SetAngularVelocity(uid, 0f, body: physics);
                }
                else
                {
                    var decay = MathF.Pow(0.95f, frameTime * 60f);
                    var linearVelocity = physics.LinearVelocity;
                    var angularVelocity = physics.AngularVelocity;
                    _physics.SetLinearVelocity(uid, linearVelocity * decay, body: physics);
                    _physics.SetAngularVelocity(uid, angularVelocity * decay, body: physics);
                }

                continue;
            }

            if (!motion.Primed || _timing.CurTime < motion.MotionStartsAt)
                continue;

            if (!motion.LaunchSoundPlayed)
            {
                if (motion.LaunchOnIgnition)
                {
                    _appearance.SetData(uid, TriggerVisuals.VisualState, TriggerVisualState.Unprimed);
                }
                else
                {
                    _appearance.SetData(uid, ConstructionVisuals.Key, "streak");
                    _appearance.SetData(uid, TriggerVisuals.VisualState, TriggerVisualState.Unprimed);
                }

                _audio.PlayPvs(LaunchSound, uid);
                motion.LaunchSoundPlayed = true;

                // Normal firework begins its flight here; admeme uses its timer duration.
                if (motion.LaunchOnIgnition)
                {
                    DropFromCarrier(uid);
                    motion.FlightEndsAt = _timing.CurTime + TimeSpan.FromSeconds(motion.FlightDuration);
                    _rmcSprite.SetColor(uid, Color.White);
                    SpawnWeldEffect(uid, motion, TimeSpan.FromSeconds(motion.FadeDuration));
                }
                else if (TryComp<ActiveTimerTriggerComponent>(uid, out var activeTimer))
                {
                    SpawnWeldEffect(uid, motion, TimeSpan.FromSeconds(activeTimer.TimeRemaining));
                }
            }

            // Normal firework: directed flight, fade, wobble, and burst.
            if (motion.LaunchOnIgnition)
            {
                TurnTowardTarget(uid, motion, physics);

                var remaining = (float) (motion.FlightEndsAt - _timing.CurTime).TotalSeconds;
                var elapsed = motion.FlightDuration - remaining;
                var alpha = Math.Clamp(1f - elapsed / motion.FadeDuration, 0f, 1f);
                _rmcSprite.SetColor(uid, Color.White.WithAlpha(alpha));

                if (_timing.CurTime >= motion.FlightEndsAt)
                {
                    _rmcExplosion.TryDoEffect(uid);
                    PlayBurst(uid, motion);
                    QueueDel(uid);
                    continue;
                }

                if (alpha <= 0f)
                {
                    motion.CurrentSpeed = 0f;
                    _physics.SetLinearVelocity(uid, Vector2.Zero, body: physics);
                    _physics.SetAngularVelocity(uid, 0f, body: physics);

                    if (_timing.CurTime >= motion.NextVisualWobble)
                    {
                        motion.NextVisualWobble = _timing.CurTime + TimeSpan.FromSeconds(motion.VisualWobbleInterval);
                        var phase = (float) _timing.CurTime.TotalSeconds * motion.VisualWobbleFrequency;
                        var offset = new Vector2(
                            MathF.Sin(phase) * motion.FrozenVisualWobbleAmplitude,
                            MathF.Sin(phase * motion.VisualWobbleVerticalFrequencyMultiplier) *
                            motion.FrozenVisualWobbleAmplitude);
                        _pointLight.SetOffset(uid, offset);
                    }
                }
                else
                {
                    AccelerateForward(uid, motion, physics, frameTime);
                }

                continue;
            }

            // Admeme firework keeps its random turning and timer-based flight.
            if (_timing.CurTime >= motion.NextTurnChange)
            {
                motion.NextTurnChange = _timing.CurTime + TimeSpan.FromSeconds(
                    _random.NextFloat(motion.TurnChangeMinDelay, motion.TurnChangeMaxDelay));
                _physics.SetAngularVelocity(uid, RandomTurnSpeed(motion), body: physics);
            }

            AccelerateForward(uid, motion, physics, frameTime);
        }
    }

    private void AccelerateForward(
        EntityUid uid,
        RMCFireworkMotionComponent motion,
        PhysicsComponent physics,
        float frameTime)
    {
        motion.CurrentSpeed = MathF.Min(
            motion.MaxForwardSpeed,
            motion.CurrentSpeed + motion.ForwardAcceleration * frameTime);
        var forward = -_transform.GetWorldRotation(uid).ToWorldVec();
        _physics.SetLinearVelocity(uid, forward * motion.CurrentSpeed, body: physics);
    }

    private void OnCollide(Entity<RMCFireworkMotionComponent> ent, ref StartCollideEvent args)
    {
        if (!ent.Comp.Primed || ent.Comp.LaunchOnIgnition)
            return;

        var forward = -_transform.GetWorldRotation(ent.Owner).ToWorldVec();
        var normal = args.WorldNormal;
        var reflected = forward - 2f * Vector2.Dot(forward, normal) * normal;

        _transform.SetWorldRotation(ent.Owner, (-reflected).ToWorldAngle());
        _physics.SetLinearVelocity(ent.Owner, reflected * ent.Comp.CurrentSpeed, body: args.OurBody);
    }

    private void OnExploded(Entity<RMCFireworkMotionComponent> ent, ref CMExplosiveTriggeredEvent args)
    {
        PlayBurst(ent.Owner, ent.Comp);
    }

    private void PlayBurst(EntityUid uid, RMCFireworkMotionComponent motion)
    {
        var coordinates = Transform(uid).Coordinates;
        _audio.PlayPvs(ExplosionSound, coordinates);

        var light = Spawn(null, coordinates);
        EnsureComp<PointLightComponent>(light);
        _pointLight.SetColor(light, RandomColor());
        _pointLight.SetRadius(light, motion.BurstLightRadius);
        _pointLight.SetEnergy(light, motion.BurstLightEnergy);
        EnsureComp<TimedDespawnComponent>(light).Lifetime = motion.BurstLightDuration;
    }

    private void SpawnWeldEffect(EntityUid uid, RMCFireworkMotionComponent motion, TimeSpan duration)
    {
        _weldEffect.SpawnWeldEffect(uid, duration, reverse: true);

        if (!TryComp<RMCWeldEffectActiveComponent>(uid, out var weldEffect))
            return;

        _transform.SetParent(weldEffect.Effect, uid);
        _transform.SetLocalPosition(weldEffect.Effect, motion.WeldEffectOffset);
    }

    private void DropFromCarrier(EntityUid uid)
    {
        if (!_container.TryGetContainingContainer((uid, null), out var container))
            return;

        var carrier = container.Owner;
        while (_container.TryGetContainingContainer((carrier, null), out var parentContainer))
        {
            carrier = parentContainer.Owner;
        }

        if (!_container.TryRemoveFromContainer(uid, force: true))
        {
            Log.Error($"Failed to drop lit firework {ToPrettyString(uid)} from carrier {ToPrettyString(carrier)}.");
            return;
        }

        var dropCoordinates = _transform.GetMoverCoordinates(carrier).SnapToGrid(EntityManager);
        _transform.SetCoordinates(uid, dropCoordinates);
        _popup.PopupEntity(Loc.GetString("rmc-firework-dropped"), uid, carrier);
    }

    private void OnPrimed(Entity<RMCFireworkMotionComponent> ent, ref RMCActiveTimerTriggerEvent args)
    {
        if (ent.Comp.DelayedExplosionAt == null)
            BeginFuse(ent);
    }

    private void OnBeforeTrigger(
        Entity<RMCFireworkMotionComponent> ent,
        ref BeforeTriggerEvent args)
    {
        if (ent.Comp.DelayedExplosionAt is { } delayedExplosionAt)
        {
            if (_timing.CurTime >= delayedExplosionAt)
                ent.Comp.DelayedExplosionAt = null;
            else
                args.Cancelled = true;

            return;
        }

        if (ent.Comp.LaunchOnIgnition || !ent.Comp.Primed)
            return;

        if (_random.NextFloat(0f, 1f) >= ent.Comp.MisfireChance)
            return;

        ent.Comp.MisfireStopEndsAt = _timing.CurTime + TimeSpan.FromSeconds(1.5f);
        ent.Comp.Primed = false;
        ent.Comp.LaunchSoundPlayed = false;
        _appearance.SetData(ent.Owner, ConstructionVisuals.Key, "icon");

        if (_random.NextFloat(0f, 1f) < ent.Comp.ReuseChance)
        {
            args.Cancelled = true;
            return;
        }

        var delay = _random.NextFloat(ent.Comp.MinDelayedExplosion, ent.Comp.MaxDelayedExplosion);
        ent.Comp.DelayedExplosionAt = _timing.CurTime + TimeSpan.FromSeconds(delay);
        args.Cancelled = true;
    }

    private void OnInteractUsing(Entity<RMCFireworkMotionComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        var isHotEvent = new IsHotEvent();
        RaiseLocalEvent(args.Used, isHotEvent);

        if (!isHotEvent.IsHot)
            return;

        // Normal firework starts its fuse directly; admeme firework starts its configured timer.
        if (ent.Comp.LaunchOnIgnition)
        {
            if (!BeginFuse(ent))
                return;

            _audio.PlayPvs(FuseSound, ent.Owner);
        }
        else
        {
            if (ent.Comp.DelayedExplosionAt != null || ent.Comp.MisfireStopEndsAt != null)
                return;

            if (!TryComp<OnUseTimerTriggerComponent>(ent.Owner, out var timer) ||
                HasComp<ActiveTimerTriggerComponent>(ent.Owner))
            {
                return;
            }

            _trigger.StartTimer((ent.Owner, timer), args.User);
        }

        args.Handled = true;
    }

    private bool BeginFuse(Entity<RMCFireworkMotionComponent> ent)
    {
        if (!TryComp<PhysicsComponent>(ent.Owner, out _) || ent.Comp.Primed)
            return false;

        ent.Comp.Primed = true;
        _pointLight.SetEnabled(ent.Owner, true);
        ent.Comp.MotionStartsAt = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.PrimingDelay);
        ent.Comp.CurrentSpeed = 0f;
        // Normal firework aims north; admeme firework turns randomly at intervals.
        if (ent.Comp.LaunchOnIgnition)
        {
            ent.Comp.TargetDirection = Angle.FromDegrees(
                _random.NextFloat(-ent.Comp.TargetDirectionDeviation, ent.Comp.TargetDirectionDeviation))
                .RotateVec(Vector2.UnitY);
        }
        else
        {
            ent.Comp.NextTurnChange = ent.Comp.MotionStartsAt;
        }

        _appearance.SetData(ent.Owner, TriggerVisuals.VisualState, TriggerVisualState.Primed);
        return true;
    }

    private void OnMapInit(Entity<RMCFireworkMotionComponent> ent, ref MapInitEvent args)
    {
        if (!TryComp<RandomSpriteComponent>(ent.Owner, out var component))
            return;

        component.Selected["FireworkBase"] = ("icon_base", RandomColor());
        component.Selected["FireworkStripe"] = ("icon_stripe", RandomColor());
        Dirty(ent.Owner, component);
    }

    private Color RandomColor()
    {
        return new Color(
            _random.NextFloat(0f, 1f),
            _random.NextFloat(0f, 1f),
            _random.NextFloat(0f, 1f));
    }

    private void TurnTowardTarget(EntityUid uid, RMCFireworkMotionComponent motion, PhysicsComponent physics)
    {
        var forward = -_transform.GetWorldRotation(uid).ToWorldVec();
        var cross = forward.X * motion.TargetDirection.Y - forward.Y * motion.TargetDirection.X;
        var error = MathF.Atan2(cross, Vector2.Dot(forward, motion.TargetDirection));
        var angularVelocity = Math.Clamp(
            error * motion.TurnResponse,
            -motion.MaxTurnSpeed,
            motion.MaxTurnSpeed);
        _physics.SetAngularVelocity(uid, angularVelocity, body: physics);
    }

    private float RandomTurnSpeed(RMCFireworkMotionComponent motion)
    {
        var direction = _random.NextFloat(0f, 1f) < 0.5f ? -1f : 1f;
        return _random.NextFloat(motion.MinTurnSpeed, motion.MaxTurnSpeed) * direction;
    }
}
