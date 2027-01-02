using System.Numerics;
using Content.Shared._RMC14.Damage.ObstacleSlamming;
using Content.Shared._RMC14.Map;
using Content.Shared._RMC14.Deferred;
using Content.Shared._RMC14.Pulling;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids.Dash;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Damage;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Tumble;

public sealed partial class XenoTumbleSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private XenoDashSmokeSystem _dashSmoke = default!;
    [Dependency] private RMCDeferredPhysicsSystem _deferredPhysics = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private RMCObstacleSlammingSystem _rmcObstacleSlamming = default!;
    [Dependency] private RMCPullingSystem _rmcPulling = default!;
    [Dependency] private RMCSizeStunSystem _sizeStun = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private XenoSystem _xeno = default!;

    private EntityQuery<PhysicsComponent> _physicsQuery;

    public const float TumbleSpeed = 30;

    public override void Initialize()
    {
        _physicsQuery = GetEntityQuery<PhysicsComponent>();

        SubscribeLocalEvent<XenoTumbleComponent, XenoTumbleActionEvent>(OnXenoTumbleAction);
        SubscribeLocalEvent<XenoTumbleComponent, ThrowDoHitEvent>(OnXenoTumbleHit);
        SubscribeLocalEvent<XenoTumbleComponent, LandEvent>(OnXenoTumbleLand);
    }

    private void OnXenoTumbleAction(Entity<XenoTumbleComponent> xeno, ref XenoTumbleActionEvent args)
    {
        if (args.Handled)
            return;

        if (!TryGetDirection(xeno, _transform.ToMapCoordinates(args.Target), out var towards))
        {
            _popup.PopupClient(Loc.GetString("rmc-xeno-tumble-not-perpendicular"), args.Target, xeno, PopupType.LargeCaution);
            return;
        }

        var diff = towards.ToVec() * xeno.Comp.Range;
        args.Handled = true;

        _rmcPulling.TryStopAllPullsFromAndOn(xeno);

        xeno.Comp.Target = diff;
        Dirty(xeno);

        _rmcObstacleSlamming.MakeImmune(xeno);
        _dashSmoke.StartDash(xeno);
        _throwing.TryThrow(xeno, diff, TumbleSpeed, animated: false);
        _audio.PlayPredicted(xeno.Comp.Sound, xeno, xeno);
    }

    public (Direction First, Direction Second) GetDirections(EntityUid xeno)
    {
        var xform = Transform(xeno);
        var rotation = _transform.GetWorldRotation(xform);

        // fix client lerp
        if (xform.NextRotation is { } next)
            rotation += next - xform.LocalRotation;

        return rotation.GetCardinalDir().GetPerpendiculars();
    }

    public bool TryGetDirection(EntityUid xeno, MapCoordinates target, out Direction direction)
    {
        var diff = target.Position - _transform.GetMapCoordinates(xeno).Position;
        direction = diff.Normalized().GetDir();
        var (first, second) = GetDirections(xeno);
        return direction == first || direction == second;
    }

    private void OnXenoTumbleHit(Entity<XenoTumbleComponent> xeno, ref ThrowDoHitEvent args)
    {
        if (!_mobState.IsAlive(xeno) || HasComp<StunnedComponent>(xeno))
        {
            xeno.Comp.Target = null;
            Dirty(xeno);
            return;
        }

        // TODO RMC14 lag compensation
        if (_mobState.IsDead(args.Target))
            return;

        if (!_deferredPhysics.TryQueueLandAndStopThrow(xeno))
            return;

        if (_timing.IsFirstTimePredicted && xeno.Comp.Target != null)
            xeno.Comp.Target = null;

        if (_hive.FromSameHive(xeno.Owner, args.Target))
            return;

        if (_net.IsServer)
            _stun.TryParalyze(args.Target, xeno.Comp.StunTime, true);

        StopTumble(xeno);

        var origin = _transform.GetMapCoordinates(xeno);
        _sizeStun.KnockBack(args.Target, origin, xeno.Comp.ImpactRange, xeno.Comp.ImpactRange, 10);

        _damageable.TryChangeDamage(
            args.Target,
            _xeno.TryApplyXenoSlashDamageMultiplier(args.Target, xeno.Comp.Damage),
            origin: xeno,
            tool: xeno,
            armorPiercing: xeno.Comp.ArmorPiercing
        );
    }

    private void OnXenoTumbleLand(Entity<XenoTumbleComponent> xeno, ref LandEvent args)
    {
        if (xeno.Comp.Target == null)
            return;

        xeno.Comp.Target = null;
        Dirty(xeno);
    }

    private void StopTumble(EntityUid xeno)
    {
        if (_physicsQuery.TryGetComponent(xeno, out var physics))
        {
            _physics.SetLinearVelocity(xeno, Vector2.Zero, body: physics);
            _physics.SetBodyStatus(xeno, physics, BodyStatus.OnGround);
        }
    }
}
