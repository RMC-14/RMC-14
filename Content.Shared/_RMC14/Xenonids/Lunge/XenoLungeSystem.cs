using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.Damage.ObstacleSlamming;
using Content.Shared._RMC14.Movement;
using Content.Shared._RMC14.Deferred;
using Content.Shared._RMC14.Pulling;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Weapons.Melee;
using Content.Shared._RMC14.Xenonids.Dash;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.StatusEffect;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Lunge;

public sealed partial class XenoLungeSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private XenoDashSmokeSystem _dashSmoke = default!;
    [Dependency] private RMCDeferredPhysicsSystem _deferredPhysics = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private RMCPullingSystem _rmcPulling = default!;
    [Dependency] private SharedRMCLagCompensationSystem _rmcLagCompensation = default!;
    [Dependency] private RMCObstacleSlammingSystem _rmcObstacleSlamming = default!;
    [Dependency] private XenoLeapSystem _leap = default!;
    [Dependency] private RMCSizeStunSystem _size = default!;

    private EntityQuery<PhysicsComponent> _physicsQuery;

    public override void Initialize()
    {
        _physicsQuery = GetEntityQuery<PhysicsComponent>();

        SubscribeAllEvent<XenoLungePredictedHitEvent>(OnPredictedHit);

        SubscribeLocalEvent<XenoLungeComponent, XenoLungeActionEvent>(OnXenoLungeAction);
        SubscribeLocalEvent<XenoLungeComponent, MeleeAttackAttemptEvent>(OnAttackAttempt);

        SubscribeLocalEvent<XenoActiveLungeComponent, ThrowDoHitEvent>(OnXenoLungeHit);
        SubscribeLocalEvent<XenoActiveLungeComponent, LandEvent>(OnXenoLungeLand);

        SubscribeLocalEvent<RMCLungeProtectionComponent, XenoLungeHitAttempt>(OnXenoLungeHitAttempt);

        SubscribeLocalEvent<XenoLungeStunnedComponent, PullStoppedMessage>(OnXenoLungeStunnedPullStopped);
    }

    private void OnPredictedHit(XenoLungePredictedHitEvent msg, EntitySessionEventArgs args)
    {
        if (_net.IsClient)
            return;

        if (args.SenderSession.AttachedEntity is not { } ent)
            return;

        if (!TryComp(ent, out XenoActiveLungeComponent? lunging))
            return;

        if (GetEntity(msg.Target) is not { Valid: true } target)
            return;

        if (!lunging.Running)
            return;

        if (lunging.Target != target)
            return;

        _rmcLagCompensation.SetLastRealTick(args.SenderSession.UserId, msg.LastRealTick);
        ApplyLungeHitEffects((ent, lunging), target, true, false);
    }

    private void OnXenoLungeAction(Entity<XenoLungeComponent> xeno, ref XenoLungeActionEvent args)
    {
        if (args.Entity is not { } target)
            return;

        if (!_xeno.CanAbilityAttackTarget(xeno, target))
            return;

        if (args.Handled)
            return;

        var attempt = new XenoLungeAttemptEvent();
        RaiseLocalEvent(xeno, ref attempt);

        if (attempt.Cancelled)
            return;

        args.Handled = true;

        _rmcPulling.TryStopAllPullsFromAndOn(xeno);

        var origin = _transform.GetMapCoordinates(xeno);
        var targetCoords = _rmcLagCompensation.GetCoordinates(target, xeno);
        var diff = targetCoords.Position - origin.Position;
        diff = diff.Normalized() * xeno.Comp.Range;

        var active = EnsureComp<XenoActiveLungeComponent>(xeno);
        active.Origin = origin;
        active.Charge = diff;
        active.Target = target;
        active.TargetCoordinates = _transform.ToMapCoordinates(targetCoords);
        active.Range = xeno.Comp.Range;
        active.StunTime = xeno.Comp.StunTime;
        Dirty(xeno);

        _rmcObstacleSlamming.MakeImmune(xeno, 0.5f);
        _dashSmoke.StartDash(xeno);
        _throwing.TryThrow(xeno, diff, 30, animated: false);

        if (!_physicsQuery.TryGetComponent(xeno, out var physics))
            return;

        // Handle close-range or same-tile lunges
        foreach (var ent in _physics.GetContactingEntities(xeno.Owner, physics))
        {
            if (ent != target)
                continue;

            if (ApplyLungeHitEffects(xeno.Owner, ent, true))
                return;
        }
    }

    private void OnAttackAttempt(Entity<XenoLungeComponent> ent, ref MeleeAttackAttemptEvent args)
    {
        var netAttacker = GetNetEntity(ent);
        if (!TryComp(GetEntity(args.Target), out XenoLungeStunnedComponent? stunned) ||
            netAttacker != stunned.Stunner)
        {
            return;
        }

        switch (args.Attack)
        {
            case DisarmAttackEvent disarm:
                args.Attack = new LightAttackEvent(disarm.Target, netAttacker, disarm.Coordinates);
                break;
        }
    }

    private void OnXenoLungeHit(Entity<XenoActiveLungeComponent> xeno, ref ThrowDoHitEvent args)
    {
        if (!_mobState.IsAlive(xeno) || HasComp<StunnedComponent>(xeno))
        {
            RemCompDeferred<XenoActiveLungeComponent>(xeno);
            return;
        }

        ApplyLungeHitEffects(xeno.AsNullable(), args.Target, true);
    }

    private void OnXenoLungeLand(Entity<XenoActiveLungeComponent> ent, ref LandEvent args)
    {
        if (!_pulling.IsPulling(ent))
            ApplyLungeHitEffects(ent.AsNullable(), ent.Comp.Target, false);

        RemCompDeferred<XenoActiveLungeComponent>(ent);
    }

    private bool ApplyLungeHitEffects(Entity<XenoActiveLungeComponent?> xeno, EntityUid targetId, bool stopThrow, bool predicted = true)
    {
        if (!Resolve(xeno, ref xeno.Comp, false))
            return false;

        if (_mobState.IsDead(targetId))
            return false;

        if (stopThrow && !_deferredPhysics.TryQueueLandAndStopThrow(xeno))
            return true;

        var ev = new XenoLungeHitAttempt(xeno);
        RaiseLocalEvent(targetId, ref ev);

        if (ev.Cancelled)
            return true;

        if (!CanGrab(xeno, targetId))
            return true;

        if (_net.IsServer)
        {
            var stunTime = _xeno.TryApplyXenoDebuffMultiplier(targetId, xeno.Comp.StunTime);
            _stun.TryParalyze(targetId, stunTime, true);

            var stunned = EnsureComp<XenoLungeStunnedComponent>(targetId);
            stunned.ExpireAt = _timing.CurTime + stunTime;
            stunned.Stunner = GetNetEntity(xeno);
            Dirty(targetId, stunned);
        }

        if (TryComp(xeno, out MeleeWeaponComponent? melee))
        {
            melee.NextAttack = _timing.CurTime;
            Dirty(xeno, melee);
        }

        if (_net.IsClient && predicted)
        {
            var predictedEv = new XenoLungePredictedHitEvent(GetNetEntity(targetId), _rmcLagCompensation.GetLastRealTick(null));
            RaiseNetworkEvent(predictedEv);
            if (_timing.InPrediction && _timing.IsFirstTimePredicted)
            {
                RaisePredictiveEvent(predictedEv);
            }
        }

        StopLunge(xeno);

        _transform.SetMapCoordinates(targetId, xeno.Comp.TargetCoordinates);

        // Fixes lunges done when hugging a wall that would otherwise not move you
        var coordinates = _transform.GetMapCoordinates(xeno);
        if (xeno.Comp.TargetCoordinates.MapId == coordinates.MapId &&
            !xeno.Comp.TargetCoordinates.InRange(coordinates, 1.25f))
        {
            var distance = xeno.Comp.TargetCoordinates.Position - coordinates.Position;
            var length = distance.Length();
            var newPosition = coordinates.Offset(((float) (length - 1.25) / length) * distance);
            _transform.SetMapCoordinates(xeno, newPosition);
        }

        _pulling.TryStartPull(xeno, targetId);
        RemCompDeferred<XenoActiveLungeComponent>(xeno);
        return true;

        var player = IoCManager.Resolve<ISharedPlayerManager>().Sessions.Select(e => e.Ping).Order();
    }

    public bool CanGrab(EntityUid xeno, EntityUid target)
    {
        if (!_xeno.CanAbilityAttackTarget(xeno, target) ||
            (_size.TryGetSize(target, out var size) && size >= RMCSizes.Big) ||
            (TryComp<XenoComponent>(target, out var xenoComp) && xenoComp.Tier >= 2)) //Fails if big or tier 2 or more
        {
            return false;
        }

        return true;
    }

    private void OnXenoLungeStunnedPullStopped(Entity<XenoLungeStunnedComponent> ent, ref PullStoppedMessage args)
    {
        if (args.PulledUid != ent.Owner)
            return;

        foreach (var effect in ent.Comp.Effects)
        {
            _statusEffects.TryRemoveStatusEffect(ent, effect);
        }

        RemCompDeferred<XenoLungeStunnedComponent>(ent.Owner);
    }

    private void OnXenoLungeHitAttempt(Entity<RMCLungeProtectionComponent> ent, ref XenoLungeHitAttempt args)
    {
        if (args.Cancelled)
            return;

        if (!TryComp(args.Lunging, out XenoActiveLungeComponent? lunging))
            return;

        args.Cancelled = _leap.AttemptBlockLeap(ent.Owner, ent.Comp.StunDuration,ent.Comp.BlockSound, args.Lunging, _transform.ToCoordinates(lunging.Origin), ent.Comp.FullProtection);
    }

    private void StopLunge(EntityUid lunging)
    {
        if (!_physicsQuery.TryGetComponent(lunging, out var physics))
            return;

        _physics.SetLinearVelocity(lunging, Vector2.Zero, body: physics);
        _physics.SetBodyStatus(lunging, physics, BodyStatus.OnGround);
    }

    public override void Update(float frameTime)
    {
        var time = _timing.CurTime;
        var stunnedQuery = EntityQueryEnumerator<XenoLungeStunnedComponent>();
        while (stunnedQuery.MoveNext(out var uid, out var stunned))
        {
            if (time < stunned.ExpireAt)
                continue;

            RemCompDeferred<XenoLungeStunnedComponent>(uid);
        }

        // var activeLungeQuery = EntityQueryEnumerator<XenoActiveLungeComponent>();
        // while (activeLungeQuery.MoveNext(out var uid, out var comp))
        // {
        //     if (!TryComp(uid, out ThrownItemComponent? thrown))
        //     {
        //         RemCompDeferred<XenoActiveLungeComponent>(uid);
        //         continue;
        //     }
        //
        //     if (comp.Origin.MapId != comp.TargetCoordinates.MapId)
        //     {
        //         _thrownItem.StopThrow(uid, thrown);
        //         continue;
        //     }
        //
        //     var coords = _transform.GetMapCoordinates(uid);
        //     var range = (comp.Origin.Position - comp.TargetCoordinates.Position).Length();
        //     if (!comp.Origin.InRange(coords, range))
        //     {
        //         if (!_pulling.IsPulling(uid))
        //             ApplyLungeHitEffects((uid, comp), comp.Target, true);
        //     }
        // }
    }
}

[ByRefEvent]
public record struct XenoLungeHitAttempt(EntityUid Lunging, bool Cancelled = false);
