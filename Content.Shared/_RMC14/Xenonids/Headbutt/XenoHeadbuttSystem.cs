using System.Numerics;
using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Damage;
using Content.Shared._RMC14.Damage.ObstacleSlamming;
using Content.Shared._RMC14.Deferred;
using Content.Shared._RMC14.Pulling;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids.Animation;
using Content.Shared._RMC14.Xenonids.Crest;
using Content.Shared._RMC14.Xenonids.Dash;
using Content.Shared._RMC14.Xenonids.Fortify;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.Effects;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Headbutt;

public sealed partial class XenoHeadbuttSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedColorFlashEffectSystem _colorFlash = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private XenoDashSmokeSystem _dashSmoke = default!;
    [Dependency] private RMCDeferredPhysicsSystem _deferredPhysics = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private RMCObstacleSlammingSystem _rmcObstacleSlamming = default!;
    [Dependency] private RMCPullingSystem _rmcPulling = default!;
    [Dependency] private SharedRMCDamageableSystem _rmcDamageable = default!;
    [Dependency] private RMCSizeStunSystem _sizeStun = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private XenoAnimationsSystem _xenoAnimations = default!;
    [Dependency] private XenoSystem _xeno = default!;

    private EntityQuery<PhysicsComponent> _physicsQuery;

    public override void Initialize()
    {
        _physicsQuery = GetEntityQuery<PhysicsComponent>();

        SubscribeLocalEvent<XenoHeadbuttComponent, XenoHeadbuttActionEvent>(OnXenoHeadbuttAction);
        SubscribeLocalEvent<XenoHeadbuttComponent, ThrowDoHitEvent>(OnXenoHeadbuttHit);
    }

    private void OnXenoHeadbuttAction(Entity<XenoHeadbuttComponent> xeno, ref XenoHeadbuttActionEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<XenoCrestComponent>(xeno, out var crest) && crest.Lowered && !_interaction.InRangeUnobstructed(xeno.Owner, args.Target))
        {
            _popup.PopupClient(Loc.GetString("rmc-xeno-headbutt-too-far"), xeno, xeno, PopupType.SmallCaution);
            return;
        }

        var attempt = new XenoHeadbuttAttemptEvent();
        RaiseLocalEvent(xeno, ref attempt);

        if (attempt.Cancelled)
            return;

        if (!_rmcActions.TryUseAction(args))
            return;

        _rmcPulling.TryStopAllPullsFromAndOn(xeno);

        args.Handled = true;
        var origin = _transform.GetMapCoordinates(xeno);
        var target = _transform.GetMapCoordinates(args.Target);
        var diff = target.Position - origin.Position;
        diff = diff.Normalized() * xeno.Comp.Range;

        xeno.Comp.Charge = diff;
        Dirty(xeno);

        _rmcObstacleSlamming.MakeImmune(xeno);

        if (TryComp<PhysicsComponent>(xeno, out var physics))
        {
            // Prevent headbutt from having longer/shorter range or skewed direction
            // based on the xeno's movement when using it.
            _physics.ResetDynamics(xeno, physics);
        }

        if (crest is not { Lowered: true })
            _dashSmoke.StartDash(xeno);

        _throwing.TryThrow(xeno, diff, doSpin: false);
    }

    private void OnXenoHeadbuttHit(Entity<XenoHeadbuttComponent> xeno, ref ThrowDoHitEvent args)
    {
        // TODO RMC14 lag compensation
        var targetId = args.Target;
        if (!_xeno.CanAbilityAttackTarget(xeno, targetId))
            return;

        if (!_deferredPhysics.TryQueueLandAndStopThrow(xeno))
            return;

        if (_timing.IsFirstTimePredicted && xeno.Comp.Charge is { } charge)
        {
            xeno.Comp.Charge = null;
            _xenoAnimations.PlayLungeAnimationEvent(xeno, charge);
        }

        if (_net.IsServer)
            _audio.PlayPvs(xeno.Comp.Sound, xeno);

        var finalDamage = xeno.Comp.Damage;

        if (TryComp<XenoCrestComponent>(xeno, out var crest) && crest.Lowered)
        {
            finalDamage.ExclusiveAdd(xeno.Comp.CrestedDamageReduction);
        }

        var damage = _damageable.TryChangeDamage(targetId, _xeno.TryApplyXenoSlashDamageMultiplier(targetId, finalDamage), armorPiercing: xeno.Comp.AP, origin: xeno, tool: xeno);
        if (damage?.GetTotal() > FixedPoint2.Zero)
        {
            var filter = Filter.Pvs(targetId, entityManager: EntityManager).RemoveWhereAttachedEntity(o => o == xeno.Owner);
            _colorFlash.RaiseEffect(Color.Red, new List<EntityUid> { targetId }, filter);
        }

        var range = GetThrowRange(xeno);
        _rmcPulling.TryStopAllPullsFromAndOn(targetId);

        StopHeadbutt(xeno);

        var origin = _transform.GetMapCoordinates(xeno);
        _sizeStun.KnockBack(targetId, origin, range, range, 10, true);

        _rmcDamageable.DoLethalDamage(targetId, origin: xeno);

        if (_net.IsServer)
            SpawnAttachedTo(xeno.Comp.Effect, targetId.ToCoordinates());
    }

    public float GetThrowRange(Entity<XenoHeadbuttComponent> xeno)
    {
        return xeno.Comp.ThrowForce +
           ((TryComp<XenoCrestComponent>(xeno, out var crest) && crest.Lowered) || (TryComp<XenoFortifyComponent>(xeno, out var fort) && fort.Fortified) ? xeno.Comp.CrestFortifiedThrowAdd : 0);
    }

    private void StopHeadbutt(EntityUid xeno)
    {
        if (_physicsQuery.TryGetComponent(xeno, out var physics))
        {
            _physics.SetLinearVelocity(xeno, Vector2.Zero, body: physics);
            _physics.SetBodyStatus(xeno, physics, BodyStatus.OnGround);
        }
    }
}
