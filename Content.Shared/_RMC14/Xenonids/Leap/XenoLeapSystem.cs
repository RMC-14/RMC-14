using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.Barricade;
using Content.Shared._RMC14.Barricade.Components;
using Content.Shared._RMC14.CameraShake;
using Content.Shared._RMC14.Damage.ObstacleSlamming;
using Content.Shared._RMC14.Entrenching;
using Content.Shared._RMC14.Movement;
using Content.Shared._RMC14.Deferred;
using Content.Shared._RMC14.Pulling;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Weapons.Melee;
using Content.Shared._RMC14.Xenonids.Dash;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Invisibility;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared.ActionBlocker;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Effects;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.GameTicking;
using Content.Shared.Hands;
using Content.Shared.IdentityManagement;
using Content.Shared.Inventory.Events;
using Content.Shared.Jittering;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Pulling.Events;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Leap;

public sealed partial class XenoLeapSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private BlindableSystem _blindable = default!;
    [Dependency] private XenoDashSmokeSystem _dashSmoke = default!;
    [Dependency] private RMCDeferredPhysicsSystem _deferredPhysics = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private FixtureSystem _fixtures = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRMCLagCompensationSystem _rmcLagCompensation = default!;
    [Dependency] private RMCPullingSystem _rmcPulling = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private XenoPlasmaSystem _xenoPlasma = default!;
    [Dependency] private DamageableSystem _damagable = default!;
    [Dependency] private SharedColorFlashEffectSystem _colorFlash = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private RMCCameraShakeSystem _cameraShake = default!;
    [Dependency] private RMCSizeStunSystem _size = default!;
    [Dependency] private RMCObstacleSlammingSystem _obstacleSlamming = default!;
    [Dependency] private SharedDirectionalAttackBlockSystem _directionalBlock = default!;

    private EntityQuery<PhysicsComponent> _physicsQuery;
    private EntityQuery<FixturesComponent> _fixturesQuery;

    private bool _logPrediction = false;

    private HashSet<EntityUid> _colliding = new();
    // TODO RMC14 not sure how many points are actually needed here to be safe, but this is a very small
    // data structure so overallocating should not cause problems.
    private Vector2[] _points = new Vector2[16];

    private readonly List<(GameTick Tick, int Substep, XenoLeapPredictedHitEvent Message, EntitySessionEventArgs Args)> _predictedHits = [];
    private bool _processingHits;

    private const string LeapSensorFixtureId = "leap-sensor";

    public override void Initialize()
    {
        _physicsQuery = GetEntityQuery<PhysicsComponent>();
        _fixturesQuery = GetEntityQuery<FixturesComponent>();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<PhysicsUpdateBeforeSolveEvent>(OnBeforeSolve);
        SubscribeAllEvent<XenoLeapPredictedHitEvent>(OnPredictedHit);

        SubscribeLocalEvent<XenoLeapComponent, XenoLeapActionEvent>(OnXenoLeapAction);
        SubscribeLocalEvent<XenoLeapComponent, XenoLeapDoAfterEvent>(OnXenoLeapDoAfter);
        SubscribeLocalEvent<XenoLeapComponent, MeleeHitEvent>(OnXenoLeapMelee);
        SubscribeLocalEvent<XenoLeapComponent, RMCMeleeUserGetRangeEvent>(OnXenoLeapingMeleeGetRange);

        SubscribeLocalEvent<RMCGrantLeapProtectionComponent, GotEquippedHandEvent>(OnEquippedHand);
        SubscribeLocalEvent<RMCGrantLeapProtectionComponent, GotUnequippedHandEvent>(OnUnequippedHand);
        SubscribeLocalEvent<RMCGrantLeapProtectionComponent, GotEquippedEvent>(OnGotEquipped);
        SubscribeLocalEvent<RMCGrantLeapProtectionComponent, GotUnequippedEvent>(OnGotUnequipped);
        SubscribeLocalEvent<RMCLeapProtectionComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<RMCLeapProtectionComponent, XenoLeapHitAttempt>(OnXenoLeapHitAttempt);

        SubscribeLocalEvent<XenoLeapingComponent, StartCollideEvent>(OnXenoLeapingDoHit);
        SubscribeLocalEvent<XenoLeapingComponent, ComponentRemove>(OnXenoLeapingRemove);
        SubscribeLocalEvent<XenoLeapingComponent, PhysicsSleepEvent>(OnXenoLeapingPhysicsSleep);
        SubscribeLocalEvent<XenoLeapingComponent, StartPullAttemptEvent>(OnXenoLeapingStartPullAttempt);
        SubscribeLocalEvent<XenoLeapingComponent, PullAttemptEvent>(OnXenoLeapingPullAttempt);
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _predictedHits.Clear();
    }

    private void OnBeforeSolve(ref PhysicsUpdateBeforeSolveEvent ev)
    {
        var substep = _rmcLagCompensation.GetClientSubstep();
        var tick = _timing.CurTick;

        _processingHits = true;
        var write = 0;
        for (var read = 0; read < _predictedHits.Count; ++read)
        {
            var item = _predictedHits[read];
            if (item.Tick < tick - 1)
            {
                // delete and don't handle
                continue;
            }
            else if (item.Tick > tick || item.Tick == tick && item.Substep > substep)
            {
                // don't delete and don't handle
                _predictedHits[write] = item;
                ++write;
                continue;
            }
            else
            {
                var handled = HandlePredictedHit(item.Message, item.Args);
                // delete only if handled
                if (handled)
                    continue;
                _predictedHits[write] = item;
                ++write;
            }
        }

        _predictedHits.RemoveRange(write, _predictedHits.Count - write);
        _processingHits = false;
    }

    private void OnPredictedHit(XenoLeapPredictedHitEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } ent)
            return;

        if (GetEntity(msg.Target) is not { Valid: true } target)
            return;

        if (msg.HitTick > _timing.CurTick + 10)
        {
            // protection against naughty clients, or weird networking issues, or server is lagging bad.
            Log.Warning($"Discarding extremely early predicted leap hit message from '{args.SenderSession} for tick {msg.HitTick}. Current tick is {_timing.CurTick}.");
            return;
        }

        if (_logPrediction)
            Log.Debug($"""
                Received predicted leap hit:
                  Session:  {args.SenderSession}
                  Cur Tick: {_timing.CurTick}
                  Target:   {msg.Target}
                  Hit Tick: {msg.HitTick}
                  Substep:  {msg.Substep}
                """);

        if (_processingHits)
        {
            Log.Error("Trying to add more predicted hits while processing predicted hits!");
            return;
        }
        _predictedHits.Add((msg.HitTick, msg.Substep, msg, args));
    }

    private bool HandlePredictedHit(XenoLeapPredictedHitEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } ent)
            return true;

        if (!TryComp(ent, out XenoLeapingComponent? leaping))
            return false; // might have simply not started leaping yet, try again later.

        if (GetEntity(msg.Target) is not { Valid: true } target)
            return true;

        if (!HasComp<XenoLeapComponent>(ent) || !leaping.Running)
            return true;

        var substep = msg.Substep;
        if (substep < 0 || substep > _rmcLagCompensation.GetSubsteps())
        {
            Log.Warning($"Predicted leap hit from '{args.SenderSession}' contained out-of-range substep {substep}. Sanitizing it.");
            substep = Math.Clamp(substep, 0, _rmcLagCompensation.GetSubsteps());
        }

        var substepAdjustment = 0;
        // predicted hit message processed late, adjust the hit backwards to try and hit
        // note that late hits are always processed on substep 0, so we add the predicted substep to reduce how far back we have to go
        if (_timing.CurTick > msg.HitTick)
        {
            substepAdjustment = -_rmcLagCompensation.GetSubsteps() + substep;
            if (_logPrediction)
                Log.Debug($"Predicted leap hit from '{args.SenderSession}' on tick {msg.HitTick} substep {substep} but it's currently {_timing.CurTick}. Adjusting by {substepAdjustment}.");
        }

        if (_net.IsServer)
        {
            _rmcLagCompensation.SetLastRealTick(args.SenderSession.UserId, msg.LastRealTick);
            if (!_rmcLagCompensation.Collides(target, ent, args.SenderSession, substepAdjustment))
                return true;
        }

        if (_logPrediction)
        {
            TryComp(ent, out TransformComponent? leaperTransform);
            TryComp(target, out TransformComponent? targetTransform);
            Log.Debug($"""
                CONFIRMED LEAP HIT!!
                    CurTick:        {_timing.CurTick}
                    Substep:        {_rmcLagCompensation.GetClientSubstep()}
                    HitTick:        {msg.HitTick}
                    HitSubtick:     {msg.Substep}
                    LastRealTick:   {msg.LastRealTick}

                    In simulation?  {_timing.InSimulation}
                    ApplyingState?  {_timing.ApplyingState}
                    FirstTimePred?  {_timing.IsFirstTimePredicted}
                    Leaper Coords:  {leaperTransform?.Coordinates}
                    Target Coords:  {targetTransform?.Coordinates}
                """);
        }
        return ApplyLeapingHitEffects((ent, leaping), target);
    }

    private void OnXenoLeapAction(Entity<XenoLeapComponent> xeno, ref XenoLeapActionEvent args)
    {
        if (args.Handled)
            return;

        var attempt = new XenoLeapAttemptEvent();
        RaiseLocalEvent(xeno, ref attempt);

        if (attempt.Cancelled)
            return;

        if (xeno.Comp.PlasmaCost > FixedPoint2.Zero &&
            !_xenoPlasma.HasPlasmaPopup(xeno.Owner, xeno.Comp.PlasmaCost))
        {
            return;
        }

        args.Handled = true;

        var ev = new XenoLeapDoAfterEvent(GetNetCoordinates(args.Target));
        var doAfter = new DoAfterArgs(EntityManager, xeno, xeno.Comp.Delay, ev, xeno)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            DamageThreshold = FixedPoint2.New(10)
        };

        _doAfter.TryStartDoAfter(doAfter);
    }

    private void OnXenoLeapDoAfter(Entity<XenoLeapComponent> xeno, ref XenoLeapDoAfterEvent args)
    {
        if (args.Handled)
            return;

        if (args.Cancelled)
        {
            _popup.PopupClient(Loc.GetString("cm-xeno-leap-cancelled"), xeno, xeno);
            return;
        }

        if (!_physicsQuery.TryGetComponent(xeno, out var physics)
            || !_fixturesQuery.TryGetComponent(xeno, out var fixtures))
            return;

        if (EnsureComp<XenoLeapingComponent>(xeno, out var leaping))
            return;

        args.Handled = true;

        leaping.KnockdownRequiresInvisibility = xeno.Comp.KnockdownRequiresInvisibility;
        leaping.DestroyObjects = xeno.Comp.DestroyObjects;
        leaping.MoveDelayTime = xeno.Comp.MoveDelayTime;
        leaping.Damage = xeno.Comp.Damage;
        leaping.HitEffect = xeno.Comp.HitEffect;
        leaping.TargetJitterTime = xeno.Comp.TargetJitterTime;
        leaping.TargetCameraShakeStrength = xeno.Comp.TargetCameraShakeStrength;
        leaping.IgnoredCollisionGroupLarge = xeno.Comp.IgnoredCollisionGroupLarge;
        leaping.IgnoredCollisionGroupSmall = xeno.Comp.IgnoredCollisionGroupSmall;

        if (xeno.Comp.PlasmaCost > FixedPoint2.Zero &&
            !_xenoPlasma.TryRemovePlasmaPopup(xeno.Owner, xeno.Comp.PlasmaCost))
        {
            return;
        }

        _rmcPulling.TryStopAllPullsFromAndOn(xeno);

        var origin = _transform.GetMapCoordinates(xeno);
        var target = _transform.ToMapCoordinates(args.Coordinates);
        var direction = target.Position - origin.Position;

        leaping.Direction = direction;

        if (direction == Vector2.Zero)
            return;

        var length = direction.Length();
        var distance = Math.Clamp(length, 0.1f, xeno.Comp.Range.Float());
        direction *= distance / length;
        var impulse = direction.Normalized() * xeno.Comp.Strength * physics.Mass;

        leaping.Origin = _transform.GetMoverCoordinates(xeno);
        leaping.ParalyzeTime = xeno.Comp.KnockdownTime;
        leaping.LeapSound = xeno.Comp.LeapSound;
        leaping.LeapEndTime = _timing.CurTime + TimeSpan.FromSeconds(direction.Length() / xeno.Comp.Strength);

        _obstacleSlamming.MakeImmune(xeno, 0.5f);
        _dashSmoke.StartDash(xeno);

        // Prevent leap from having longer/shorter range or skewed direction
        // based on the xeno's movement when using it.
        _physics.ResetDynamics(xeno, physics);

        _physics.ApplyLinearImpulse(xeno, impulse, body: physics);
        _physics.SetBodyStatus(xeno, physics, BodyStatus.InAir);

        var collisionGroup = (int) leaping.IgnoredCollisionGroupSmall;
        if (_size.TryGetSize(xeno, out var size) && size > RMCSizes.SmallXeno)
            collisionGroup = (int) leaping.IgnoredCollisionGroupLarge;

        var fixture = fixtures.Fixtures.First();
        _physics.SetCollisionMask(xeno, fixture.Key, fixture.Value, fixture.Value.CollisionMask & ~collisionGroup);

        if (!fixtures.Fixtures.ContainsKey(LeapSensorFixtureId))
        {
            _fixtures.TryCreateFixture(
                xeno,
                fixture.Value.Shape,
                LeapSensorFixtureId,
                density: 0f,
                hard: false,
                collisionMask: (int)(CollisionGroup.MobCollision | CollisionGroup.MobMask),
                manager: fixtures,
                body: physics);
        }

        var contacts = _physics.GetContacts((xeno, fixtures));
        _colliding.Clear();

        //Handle close-range or same-tile leaps
        while (contacts.MoveNext(out var contact))
        {
            // Approximate contacts don't count.
            if (!contact.IsTouching)
                continue;

            var otherEnt = contact.OtherEnt(xeno);
            if (_colliding.Contains(otherEnt))
                continue;

            // Ignore non-hard collisions if they don't involve our leap sensor
            if (!contact.Hard
                && contact.FixtureAId != LeapSensorFixtureId
                && contact.FixtureBId != LeapSensorFixtureId)
                continue;

            // Ignore non-hard collisions if the two bodies can hard collide.
            // Hard collisions have much more accurate collision data, so we prefer those collisions instead.
            // Especially with some entities like barricades where the fixture is long, thin, and offset from the center.
            if (!contact.Hard
                && _physics.IsHardCollidable((contact.EntityA, null, contact.BodyA), (contact.EntityB, null, contact.BodyB)))
                continue;

            Vector2 toContact;
            if (contact.Manifold.PointCount > 0 && contact.Manifold.PointCount <= _points.Length)
            {
                // hard contact handling is geometry-aware
                contact.GetWorldManifold(
                    _physics.GetPhysicsTransform(contact.EntityA),
                    _physics.GetPhysicsTransform(contact.EntityB),
                    out _,
                    _points);
                toContact = _points[0] - origin.Position;
            }
            else
            {
                // soft contact handling just cares about origins
                toContact = _transform.GetWorldPosition(otherEnt) - origin.Position;
            }
            // If the leaper is trying to move AWAY from the contact, ignore it.
            if (Vector2.Dot(direction, toContact) < 0)
                continue;

            _colliding.Add(otherEnt);
        }

        foreach (var ent in _colliding)
        {
            if (_hive.FromSameHive(xeno.Owner, ent))
                continue;

            if (ApplyLeapingHitEffects((xeno, leaping), ent))
                return;
        }
    }

    private void OnXenoLeapMelee(Entity<XenoLeapComponent> xeno, ref MeleeHitEvent args)
    {
        if (!xeno.Comp.UnrootOnMelee)
            return;

        if (!args.IsHit || args.HitEntities.Count == 0)
            return;

        foreach (var entity in args.HitEntities)
        {
            if (!_xeno.CanAbilityAttackTarget(xeno, entity))
                return;

            if (TryComp<SlowedDownComponent>(xeno, out var root) && root.SprintSpeedModifier == 0f)
            {
                RemComp<SlowedDownComponent>(xeno);
                _movementSpeed.RefreshMovementSpeedModifiers(xeno);
            }

            xeno.Comp.LastHit = null;
            xeno.Comp.LastHitAt = null;
            Dirty(xeno);
            break;
        }
    }

    private void OnXenoLeapingMeleeGetRange(Entity<XenoLeapComponent> ent, ref RMCMeleeUserGetRangeEvent args)
    {
        if (ent.Comp.LastHit == null ||
            ent.Comp.LastHit != args.Target ||
            _timing.CurTime > ent.Comp.LastHitAt + ent.Comp.MoveDelayTime)
        {
            return;
        }

        args.Range = ent.Comp.LastHitRange;
    }

    private void OnXenoLeapingDoHit(Entity<XenoLeapingComponent> xeno, ref StartCollideEvent args)
    {
        if (!args.OurFixture.Hard || !args.OtherFixture.Hard)
        {
            // Ignore non-hard collisions if they don't involve our leap sensor
            if (args.OurFixtureId != LeapSensorFixtureId)
                return;

            // Ignore non-hard collisions if the two bodies can hard collide.
            // Hard collisions have much more accurate collision data, so we prefer those collisions instead.
            // Especially with some entities like barricades where the fixture is long, thin, and offset from the center.
            if (_physics.IsHardCollidable((args.OurEntity, null, args.OurBody), (args.OtherEntity, null, args.OtherBody)))
                return;
        }

        Vector2 toContact;
        if (args.PointCount > 0)
        {
            // hard contact is geometry-aware
            toContact = args.WorldPoints[0] - _transform.GetWorldPosition(xeno);
        }
        else
        {
            // soft contact only cares about origins
            toContact = _transform.GetWorldPosition(args.OtherEntity) - _transform.GetWorldPosition(xeno);
        }
        // Ignore collision if moving away from the collision point.
        if (Vector2.Dot(xeno.Comp.Direction, toContact) < 0)
            return;

        ApplyLeapingHitEffects(xeno, args.OtherEntity);
    }

    private void OnXenoLeapingRemove(Entity<XenoLeapingComponent> ent, ref ComponentRemove args)
    {
        if (_timing.ApplyingState)
            return;

        StopLeap(ent);
    }

    private void OnXenoLeapingPhysicsSleep(Entity<XenoLeapingComponent> ent, ref PhysicsSleepEvent args)
    {
        StopLeap(ent);
    }

    private void OnXenoLeapingStartPullAttempt(Entity<XenoLeapingComponent> ent, ref StartPullAttemptEvent args)
    {
        args.Cancel();
    }

    private void OnXenoLeapingPullAttempt(Entity<XenoLeapingComponent> ent, ref PullAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnXenoLeapHitAttempt(Entity<RMCLeapProtectionComponent> ent, ref XenoLeapHitAttempt args)
    {
        if (args.Cancelled)
            return;

        if (!TryComp(args.Leaper, out XenoLeapingComponent? leaping))
            return;

        args.Cancelled = AttemptBlockLeap(ent.Owner, ent.Comp.StunDuration, ent.Comp.BlockSound, args.Leaper, leaping.Origin, ent.Comp.FullProtection);
    }

    private void OnGotEquipped(Entity<RMCGrantLeapProtectionComponent> ent, ref GotEquippedEvent args)
    {
        if (_timing.ApplyingState)
            return;

        if ((ent.Comp.Slots & args.SlotFlags) == 0)
            return;

        ApplyLeapProtection(args.Equipee, ent);
    }

    private void OnGotUnequipped(Entity<RMCGrantLeapProtectionComponent> ent, ref GotUnequippedEvent args)
    {
        if (_timing.ApplyingState)
            return;

        if ((ent.Comp.Slots & args.SlotFlags) == 0)
            return;

        if (!RemoveLeapProtection(args.Equipee, ent))
            return;

        RemCompDeferred<RMCLeapProtectionComponent>(args.Equipee);
    }

    private void OnEquippedHand(Entity<RMCGrantLeapProtectionComponent> ent, ref GotEquippedHandEvent args)
    {
        if (!ent.Comp.ProtectsInHand)
            return;

        ApplyLeapProtection(args.User, ent);
    }

    private void OnUnequippedHand(Entity<RMCGrantLeapProtectionComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (!ent.Comp.ProtectsInHand)
            return;

        if (!RemoveLeapProtection(args.User, ent))
            return;

        RemCompDeferred<RMCLeapProtectionComponent>(args.User);
    }

    private void OnMapInit(Entity<RMCLeapProtectionComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.InherentStunDuration == null)
            return;

        ent.Comp.StunDuration = ent.Comp.InherentStunDuration.Value;
    }

    /// <summary>
    ///     Apply the <see cref="RMCLeapProtectionComponent"/> to the given entity.
    /// </summary>
    /// <param name="receiver">The entity that receives the <see cref="RMCLeapProtectionComponent"/></param>
    /// <param name="protection">The entity that provides the component using <see cref="RMCGrantLeapProtectionComponent"/></param>
    private void ApplyLeapProtection(EntityUid receiver, Entity<RMCGrantLeapProtectionComponent> protection)
    {
        var leapProtection = EnsureComp<RMCLeapProtectionComponent>(receiver);
        leapProtection.ProtectionProviders.Add(protection);

        if (protection.Comp.StunDuration >= leapProtection.StunDuration)
        {
            leapProtection.StunDuration = protection.Comp.StunDuration;
            leapProtection.BlockSound = protection.Comp.BlockSound;
        }

        Dirty(receiver, leapProtection);
    }

    /// <summary>
    ///     Remove the entity with the <see cref="RMCGrantLeapProtectionComponent"/> from the list of entities that
    ///     provide the <see cref="RMCLeapProtectionComponent"/> to the user.
    ///     Then check if there are any other entities equipped that provide the component.
    /// </summary>
    /// <param name="user">The entity that unequipped an entity with <see cref="RMCGrantLeapProtectionComponent"/></param>
    /// <param name="protection">The entity that got unequipped</param>
    /// <returns>If the entity should keep the <see cref="RMCLeapProtectionComponent"/></returns>
    private bool RemoveLeapProtection(EntityUid user, Entity<RMCGrantLeapProtectionComponent> protection)
    {
        if (!TryComp(user, out RMCLeapProtectionComponent? leapProtection))
            return true;

        var stunDuration = new TimeSpan();
        leapProtection.ProtectionProviders.Remove(protection);

        // Set the inherent stun duration if it exists.
        if (leapProtection.InherentStunDuration != null)
        {
            stunDuration = leapProtection.InherentStunDuration.Value;
            leapProtection.InherentBlockSound = leapProtection.InherentBlockSound;
        }

        // Check if there are any other entities equipped that provide leap protection.
        foreach (var protectionGranter in leapProtection.ProtectionProviders)
        {
            if (!TryComp(protectionGranter, out RMCGrantLeapProtectionComponent? grantProtection) ||
                grantProtection.StunDuration < stunDuration)
                continue;

            stunDuration = grantProtection.StunDuration;
            leapProtection.BlockSound = grantProtection.BlockSound;
        }

        // Don't remove the component if it's inherent or if another component provides protection.
        if (stunDuration != TimeSpan.Zero)
        {
            leapProtection.StunDuration = stunDuration;
            Dirty(user, leapProtection);
            return false;
        }

        return true;
    }

    public bool AttemptBlockLeap(EntityUid blocker, TimeSpan stunDuration, SoundSpecifier blockSound, EntityUid leaper, EntityCoordinates leapOrigin, bool omnidirectionalProtection = false)
    {
        if (!_directionalBlock.IsFacingTarget(blocker, leaper, leapOrigin) && !omnidirectionalProtection)
            return false;

        if (HasComp<BarricadeComponent>(blocker) && (!TryComp(blocker, out BarbedComponent? barbed) || !barbed.IsBarbed))
            return false;

        if (_size.TryGetSize(leaper, out var size) && size >= RMCSizes.Big && !HasComp<BarbedComponent>(blocker))
            return false;

        var blockerCoordinates = _transform.GetMapCoordinates(blocker, Transform(blocker));

        if (size < RMCSizes.Big)
            _stun.TryParalyze(leaper, stunDuration, true);

        _size.KnockBack(leaper, blockerCoordinates, ignoreSize: true);
        _audio.PlayPredicted(blockSound, leaper, leaper);

        var selfMessage = Loc.GetString("rmc-obstacle-slam-self", ("object", Identity.Name(blocker, EntityManager, leaper)));

        _popup.PopupClient(selfMessage, leaper, leaper, PopupType.MediumCaution);

        var others = Filter.PvsExcept(leaper).Recipients;
        foreach (var other in others)
        {
            if (other.AttachedEntity is not { } otherEnt)
                continue;

            var othersMessage = Loc.GetString("rmc-obstacle-slam-others", ("ent", Identity.Name(leaper, EntityManager, otherEnt)), ("object", Identity.Name(blocker, EntityManager, otherEnt)));
            _popup.PopupEntity(othersMessage, leaper, otherEnt, PopupType.MediumCaution);
        }

        return true;
    }

    private bool IsValidLeapHit(Entity<XenoLeapingComponent> xeno, EntityUid target)
    {
        if (xeno.Comp.KnockedDown || xeno.Comp.Stopped)
            return false;

        if (xeno.Comp.DestroyObjects && TryComp<XenoLeapDestroyOnPassComponent>(target, out var destroy))
        {
            if (_net.IsServer)
            {
                for (var i = 0; i < destroy.Amount; i++)
                {
                    if (destroy.SpawnPrototype != null)
                        SpawnAtPosition(destroy.SpawnPrototype, target.ToCoordinates());
                }

                QueueDel(target);
            }

            _physics.SetCanCollide(target, false, force: true);
            return false;
        }

        return CanHit(target);
    }

    public bool CanHit(EntityUid target)
    {
        if ((HasComp<XenoParasiteComponent>(target) ||
            !HasComp<MobStateComponent>(target)) &&
            !HasComp<RMCLeapProtectionComponent>(target))
        {
            return false;
        }

        if (_standing.IsDown(target) || HasComp<XenoRestingComponent>(target))
            return false;

        if (HasComp<LeapIncapacitatedComponent>(target))
            return false;

        if (_size.TryGetSize(target, out var size) && size >= RMCSizes.Big)
            return false;

        if (size == RMCSizes.VerySmallXeno)
            return false;

        return true;
    }

    private bool ApplyLeapingHitEffects(Entity<XenoLeapingComponent> xeno, EntityUid target)
    {
        if (!IsValidLeapHit(xeno, target))
            return false;

        if (_hive.FromSameHive(xeno.Owner, target))
        {
            StopLeap(xeno);
            return true;
        }

        var leapEv = new XenoLeapHitAttempt(xeno.Owner);
        RaiseLocalEvent(target, ref leapEv);

        if (leapEv.Cancelled)
        {
            xeno.Comp.KnockedDown = true;
            StopLeap(xeno);
            Dirty(xeno);
            return true;
        }

        if (!HasComp<MobStateComponent>(target) || _mobState.IsIncapacitated(target))
            return false;

        xeno.Comp.KnockedDown = true;
        Dirty(xeno);

        if (TryComp(xeno, out XenoLeapComponent? leap))
        {
            leap.LastHit = target;
            leap.LastHitAt = _timing.CurTime;
            Dirty(xeno, leap);
        }

        if (_physicsQuery.TryGetComponent(xeno, out var physics))
        {
            _physics.SetBodyStatus(xeno, physics, BodyStatus.OnGround);

            if (physics.Awake)
                _deferredPhysics.TryQueueRegenerateContacts(xeno);
        }

        if (!xeno.Comp.KnockdownRequiresInvisibility || HasComp<XenoActiveInvisibleComponent>(xeno))
        {
            var victim = EnsureComp<LeapIncapacitatedComponent>(target);
            victim.RecoverAt = _timing.CurTime + xeno.Comp.ParalyzeTime;
            Dirty(target, victim);

            _stun.TrySlowdown(xeno, xeno.Comp.MoveDelayTime, true, 0f, 0f);

            if (_net.IsServer)
                _stun.TryParalyze(target, _xeno.TryApplyXenoDebuffMultiplier(target, xeno.Comp.ParalyzeTime), true);
        }

        if (xeno.Comp.HitEffect != null)
        {
            if (_net.IsServer)
                SpawnAttachedTo(xeno.Comp.HitEffect, target.ToCoordinates());
        }

        var damage = _damagable.TryChangeDamage(target, _xeno.TryApplyXenoSlashDamageMultiplier(target, xeno.Comp.Damage), origin: xeno, tool: xeno);
        if (damage?.GetTotal() > FixedPoint2.Zero)
        {
            var filter = Filter.Pvs(target, entityManager: EntityManager).RemoveWhereAttachedEntity(o => o == xeno.Owner);
            _colorFlash.RaiseEffect(Color.Red, new List<EntityUid> { target }, filter);
        }

        _jitter.DoJitter(target, xeno.Comp.TargetJitterTime, false);
        _cameraShake.ShakeCamera(target, 2, xeno.Comp.TargetCameraShakeStrength);

        var ev = new XenoLeapHitEvent(xeno, target);
        RaiseLocalEvent(xeno, ref ev);

        if (!xeno.Comp.PlayedSound && _net.IsServer)
        {
            xeno.Comp.PlayedSound = true;
            _audio.PlayPvs(xeno.Comp.LeapSound, xeno);
        }

        if (_net.IsClient)
        {
            var predictedEv = new XenoLeapPredictedHitEvent(
                GetNetEntity(target),
                _rmcLagCompensation.GetLastRealTick(null),
                _timing.CurTick,
                _rmcLagCompensation.GetClientSubstep());
            if (_timing.InPrediction && _timing.IsFirstTimePredicted)
            {
                if (_logPrediction)
                {
                    // Leap code causes this to spam the console a bit
                    TryComp(xeno, out TransformComponent? leaperTransform);
                    TryComp(target, out TransformComponent? targetTransform);
                    Log.Debug($"""
                        SENDING PREDICTED LEAP HIT!!
                          CurTick:        {_timing.CurTick}
                          LastRealTick:   {_rmcLagCompensation.GetLastRealTick(null)}
                          Phys Substep:   {_rmcLagCompensation.GetCurrentSubstep()}
                          In simulation?  {_timing.InSimulation}
                          ApplyingState?  {_timing.ApplyingState}
                          FirstTimePred?  {_timing.IsFirstTimePredicted}
                          Substep:        {_rmcLagCompensation.GetClientSubstep()}
                          Leaper Coords:  {leaperTransform?.Coordinates}
                          Target Coords:  {targetTransform?.Coordinates}
                        """);
                }

                RaisePredictiveEvent(predictedEv);
            }
        }

        StopLeap(xeno);
        return true;
    }

    private void StopLeap(Entity<XenoLeapingComponent> leaping)
    {
        if (leaping.Comp.Stopped)
            return;

        leaping.Comp.Stopped = true; // doesn't have to be dirtied, comp will be removed

        if (_physicsQuery.TryGetComponent(leaping, out var physics))
        {
            _physics.SetLinearVelocity(leaping, Vector2.Zero, body: physics);
            _physics.SetBodyStatus(leaping, physics, BodyStatus.OnGround);
        }

        if (_fixturesQuery.TryGetComponent(leaping, out var fixtures))
        {
            var collisionGroup = (int)leaping.Comp.IgnoredCollisionGroupSmall;
            if (_size.TryGetSize(leaping, out var size) && size > RMCSizes.SmallXeno)
                collisionGroup = (int)leaping.Comp.IgnoredCollisionGroupLarge;

            var fixture = fixtures.Fixtures.First();
            _physics.SetCollisionMask(leaping, fixture.Key, fixture.Value, fixture.Value.CollisionMask | collisionGroup);

            _fixtures.DestroyFixture(leaping, LeapSensorFixtureId, manager: fixtures);
        }

        RemCompDeferred<XenoLeapingComponent>(leaping);

        var ev = new XenoLeapStoppedEvent();
        RaiseLocalEvent(leaping, ref ev);
    }

    public void SetRange(Entity<XenoLeapComponent?> ent, float range)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        ent.Comp.Range = range;
        Dirty(ent);
    }

    public override void Update(float frameTime)
    {
        var time = _timing.CurTime;
        var leaping = EntityQueryEnumerator<XenoLeapingComponent>();
        while (leaping.MoveNext(out var uid, out var comp))
        {
            if (!comp.Running || time < comp.LeapEndTime)
                continue;

            StopLeap((uid, comp));
        }

        if (_net.IsClient)
            return;

        var incapacitated = EntityQueryEnumerator<LeapIncapacitatedComponent>();
        while (incapacitated.MoveNext(out var uid, out var victim))
        {
            if (!victim.Running || victim.RecoverAt > time)
                continue;

            RemCompDeferred<LeapIncapacitatedComponent>(uid);
            _blindable.UpdateIsBlind(uid);
            _actionBlocker.UpdateCanMove(uid);
        }
    }
}

[ByRefEvent]
public record struct XenoLeapHitAttempt(EntityUid Leaper, bool Cancelled = false);

[ByRefEvent]
public record struct XenoLeapStoppedEvent;
