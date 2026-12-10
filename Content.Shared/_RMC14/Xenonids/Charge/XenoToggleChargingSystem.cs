using System.Numerics;
using Content.Shared._RMC14.Actions;
using Content.Shared._RMC14.Damage;
using Content.Shared._RMC14.Damage.ObstacleSlamming;
using Content.Shared._RMC14.Emote;
using Content.Shared._RMC14.Entrenching;
using Content.Shared._RMC14.Map;
using Content.Shared._RMC14.Pulling;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.HiveLeader;
using Content.Shared._RMC14.Xenonids.Plasma;
using Content.Shared.Actions;
using Content.Shared.CCVar;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Charge;

public sealed partial class XenoToggleChargingSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private SharedMoverController _moverController = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedRMCActionsSystem _rmcActions = default!;
    [Dependency] private SharedRMCDamageableSystem _rmcDamageable = default!;
    [Dependency] private SharedRMCEmoteSystem _rmcEmote = default!;
    [Dependency] private RMCObstacleSlammingSystem _rmcObstacleSlamming = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedXenoHiveSystem _xenoHive = default!;
    [Dependency] private XenoPlasmaSystem _xenoPlasma = default!;
    [Dependency] private RMCPullingSystem _rmcPulling = default!;

    private readonly ProtoId<DamageTypePrototype> _blunt = "Blunt";
    // Used when checking if the charger is moving towards or away from a hard collision.
    // 0 means parallel collisions collide, and moving even slightly away doesn't collide.
    // Anything more positive means the charger must be moving more towards the collision,
    // anything negative means the charger can be moving more away from the collision.
    private readonly double _hardCollsionLeeway = Math.Sin(MathHelper.DegreesToRadians(1));

    private EntityQuery<InputMoverComponent> _inputMoverQuery;
    private EntityQuery<XenoToggleChargingComponent> _xenoToggleChargingQuery;
    private EntityQuery<ActiveXenoToggleChargingComponent> _activeXenoToggleChargingQuery;
    private EntityQuery<XenoToggleChargingRecentlyHitComponent> _xenoToggleChargingRecentlyHitQuery;

    private bool _relativeMovement;
    private readonly HashSet<(Entity<ActiveXenoToggleChargingComponent> Crusher, EntityUid Target)> _hit = new();

    public override void Initialize()
    {
        _inputMoverQuery = GetEntityQuery<InputMoverComponent>();
        _xenoToggleChargingQuery = GetEntityQuery<XenoToggleChargingComponent>();
        _activeXenoToggleChargingQuery = GetEntityQuery<ActiveXenoToggleChargingComponent>();
        _xenoToggleChargingRecentlyHitQuery = GetEntityQuery<XenoToggleChargingRecentlyHitComponent>();

        SubscribeLocalEvent<XenoToggleChargingComponent, XenoToggleChargingActionEvent>(OnXenoToggleChargingAction);

        SubscribeLocalEvent<ActiveXenoToggleChargingComponent, MapInitEvent>(OnActiveToggleChargingMapInit);
        SubscribeLocalEvent<ActiveXenoToggleChargingComponent, ComponentRemove>(OnActiveToggleChargingRemove);
        SubscribeLocalEvent<ActiveXenoToggleChargingComponent, RefreshMovementSpeedModifiersEvent>(
            OnActiveToggleChargingSpeed);
        SubscribeLocalEvent<ActiveXenoToggleChargingComponent, MoveInputEvent>(OnActiveToggleChargingMoveInput);
        SubscribeLocalEvent<ActiveXenoToggleChargingComponent, MoveEvent>(OnActiveToggleChargingMove);
        SubscribeLocalEvent<ActiveXenoToggleChargingComponent, StartCollideEvent>(OnActiveToggleChargingCollide);
        SubscribeLocalEvent<ActiveXenoToggleChargingComponent, MobStateChangedEvent>(
            OnActiveToggleChargingMobStateChanged);

        SubscribeLocalEvent<XenoToggleChargingDamageComponent, XenoToggleChargingCollideEvent>(OnChargingDamageCollide);

        SubscribeLocalEvent<XenoToggleChargingKnockbackComponent, XenoToggleChargingCollideEvent>(
            OnChargingKnockbackCollide);
        SubscribeLocalEvent<XenoToggleChargingKnockbackComponent, AttemptMobTargetCollideEvent>(
            OnChargingKnockbackAttemptCollide);

        SubscribeLocalEvent<XenoToggleChargingParalyzeComponent, XenoToggleChargingCollideEvent>(
            OnChargingParalyzeCollide);

        SubscribeLocalEvent<XenoToggleChargingStopComponent, XenoToggleChargingCollideEvent>(OnChargingStopCollide);

        SubscribeLocalEvent<HiveLeaderComponent, XenoToggleChargingCollideEvent>(OnLeaderCollide);

        Subs.CVar(_config, CCVars.RelativeMovement, v => _relativeMovement = v, true);

        UpdatesAfter.Add(typeof(SharedPhysicsSystem));
    }

    private void OnChargingDamageCollide(Entity<XenoToggleChargingDamageComponent> damage,
        ref XenoToggleChargingCollideEvent args)
    {
        args.Handled = true;

        var ent = args.Charger;
        if (ent.Comp.Stage < damage.Comp.MinimumStage)
            return;

        if (_net.IsServer)
            _audio.PlayPvs(damage.Comp.Sound, _transform.GetMoverCoordinates(damage));

        var damageable = CompOrNull<DamageableComponent>(damage);

        // TODO RMC14 this needs to keep the charge going if the entity is deleted (or queue deleted)
        if (damage.Comp.Destroy)
        {
            if (_net.IsServer)
            {
                _popup.PopupEntity(
                    Loc.GetString("rmc-xeno-charge-plow-through", ("xeno", ent), ("target", damage)),
                    damage,
                    PopupType.SmallCaution
                );
            }

            QueueDel(damage.Owner);
        }
        else
        {
            if (_net.IsServer)
            {
                _popup.PopupEntity(
                    Loc.GetString("rmc-xeno-charge-smashes", ("xeno", ent), ("target", damage)),
                    damage,
                    PopupType.SmallCaution
                );
            }

            var stage = ent.Comp.Stage;
            if (damage.Comp.StageMultipliers != null &&
                damage.Comp.StageMultipliers.TryGetValue(stage, out var stageMult))
            {
                stage = stageMult * stageMult;
            }
            else if (damage.Comp.DefaultMultiplier != 0)
            {
                stage = damage.Comp.DefaultMultiplier * damage.Comp.DefaultMultiplier;
            }
            else if (stage < damage.Comp.MinimumStage)
            {
                stage = damage.Comp.MinimumStage;
            }

            if (damage.Comp.Damage != null)
                _damageable.TryChangeDamage(damage, damage.Comp.Damage * stage, damageable: damageable, shouldIgnoreClawLogic: true, origin: args.Charger, tool: args.Charger);

            if (damage.Comp.ArmorPiercingDamage != null)
            {
                _damageable.TryChangeDamage(
                    damage,
                    damage.Comp.ArmorPiercingDamage * stage,
                    damageable: damageable,
                    armorPiercing: damage.Comp.ArmorPiercing,
                    shouldIgnoreClawLogic: true,
                    origin: args.Charger,
                    tool: args.Charger
                );
            }

            if (damage.Comp.PercentageDamage > FixedPoint2.Zero &&
                _rmcDamageable.TryGetDestroyedAt(ent, out var destroyed))
            {
                var bluntDamage = new DamageSpecifier();
                bluntDamage.DamageDict[_blunt] = destroyed.Value * damage.Comp.PercentageDamage * stage;
                _damageable.TryChangeDamage(damage, bluntDamage, damageable: damageable, shouldIgnoreClawLogic: true, origin: args.Charger, tool: args.Charger);
            }
        }

        if (_net.IsClient &&
            damageable != null &&
            damage.Comp.DestroyDamage > FixedPoint2.Zero &&
            damageable.TotalDamage >= damage.Comp.DestroyDamage)
        {
            QueueDel(damage.Owner);
        }

        if (damage.Comp.Unanchor &&
            !TerminatingOrDeleted(damage) &&
            !EntityManager.IsQueuedForDeletion(damage))
        {
            _transform.Unanchor(damage);
        }

        if (damage.Comp.Stop)
            ResetCharging(ent, false);
        else if (damage.Comp.StageLoss > 0)
            IncrementStages(ent, -damage.Comp.StageLoss);
    }

    private void OnChargingKnockbackCollide(Entity<XenoToggleChargingKnockbackComponent> ent,
        ref XenoToggleChargingCollideEvent args)
    {
        args.Handled = true;

        if (TryComp(ent, out TransformComponent? xform) &&
            xform.Anchored)
        {
            ResetStage(args.Charger);
            return;
        }

        if (!ent.Comp.Enabled ||
            args.Charger.Comp.Stage == 0)
        {
            ResetStage(args.Charger);
            return;
        }

        // TODO RMC14 two chargers colliding
        _rmcPulling.TryStopAllPullsFromAndOn(ent);

        if (_xenoHive.FromSameHive(ent.Owner, args.Charger.Owner))
            _rmcObstacleSlamming.MakeImmune(ent);

        var direction = args.Charger.Comp.Direction;
        if (direction == DirectionFlag.None)
            return;

        // TODO RMC14 make this take into account relative position instead of being a 50/50 like 13
        var perpendiculars = direction.AsDir().GetPerpendiculars();
        var perpendicular = _random.Prob(0.5f) ? perpendiculars.First : perpendiculars.Second;
        var diff = perpendicular.ToVec().Normalized();

        _throwing.TryThrow(ent, diff, compensateFriction: true);
        IncrementStages(args.Charger, ent.Comp.StageLoss);

        if (_net.IsServer)
        {
            _audio.PlayPvs(ent.Comp.Sound, ent);
            // TODO RMC14 target msg
            // var userMsg = Loc.GetString("rmc-xeno-charge-knockback-self", ("target", ent));
            var othersMsg = Loc.GetString("rmc-xeno-charge-knockback-others", ("user", args.Charger), ("target", ent));
            _popup.PopupEntity(othersMsg, ent, PopupType.MediumCaution);
        }
    }

    private void OnChargingKnockbackAttemptCollide(Entity<XenoToggleChargingKnockbackComponent> ent,
        ref AttemptMobTargetCollideEvent args)
    {
        if (!_activeXenoToggleChargingQuery.TryComp(args.Entity, out var active) ||
            active.Stage <= 0)
        {
            return;
        }

        args.Cancelled = true;
    }

    private void OnChargingParalyzeCollide(Entity<XenoToggleChargingParalyzeComponent> ent,
        ref XenoToggleChargingCollideEvent args)
    {
        args.Handled = true;

        var stage = args.Charger.Comp.Stage;
        if (stage <= 0)
            return;

        if (!_xenoToggleChargingQuery.TryComp(args.Charger, out var charging))
            return;

        var duration = stage >= charging.MaxStage
            ? ent.Comp.MaxStageDuration
            : ent.Comp.Duration;
        _stun.TryParalyze(ent, duration, false);
    }

    private void OnChargingStopCollide(Entity<XenoToggleChargingStopComponent> ent,
        ref XenoToggleChargingCollideEvent args)
    {
        args.Handled = true;
        ResetStage(args.Charger);
    }

    private void OnLeaderCollide(Entity<HiveLeaderComponent> ent, ref XenoToggleChargingCollideEvent args)
    {
        args.Handled = true;
        ResetStage(args.Charger);
    }


    private void OnXenoToggleChargingAction(Entity<XenoToggleChargingComponent> ent,
        ref XenoToggleChargingActionEvent args)
    {
        if (_timing.ApplyingState)
            return;

        if (RemComp<ActiveXenoToggleChargingComponent>(ent))
            return;

        if (!TryComp(ent, out InputMoverComponent? mover))
            return;

        var direction = GetHeldButton(ent, mover.HeldMoveButtons);
        var active = new ActiveXenoToggleChargingComponent();
        AddComp(ent, active, true);

        // Moving diagonally
        if ((direction & (direction - 1)) != DirectionFlag.None)
            return;

        active.Direction = direction;
        Dirty(ent, active);
    }

    private void OnActiveToggleChargingMapInit(Entity<ActiveXenoToggleChargingComponent> ent, ref MapInitEvent args)
    {
        _movementSpeed.RefreshMovementSpeedModifiers(ent);

        foreach (var action in _rmcActions.GetActionsWithEvent<XenoToggleChargingActionEvent>(ent))
        {
            _actions.SetToggled((action, action), true);
        }
    }

    private void OnActiveToggleChargingRemove(Entity<ActiveXenoToggleChargingComponent> ent, ref ComponentRemove args)
    {
        _movementSpeed.RefreshMovementSpeedModifiers(ent);

        foreach (var action in _rmcActions.GetActionsWithEvent<XenoToggleChargingActionEvent>(ent))
        {
            _actions.SetToggled((action, action), false);
        }
    }

    private void OnActiveToggleChargingSpeed(Entity<ActiveXenoToggleChargingComponent> ent,
        ref RefreshMovementSpeedModifiersEvent args)
    {
        if (ent.Comp.Stage == 0)
            return;

        if (!_xenoToggleChargingQuery.TryComp(ent, out var charging))
            return;

        var speed = 1 + ent.Comp.Stage * charging.SpeedPerStage;
        args.ModifySpeed(speed, speed);
    }

    private void OnActiveToggleChargingMoveInput(Entity<ActiveXenoToggleChargingComponent> ent, ref MoveInputEvent args)
    {
        var direction = GetHeldButton(ent, args.Entity.Comp.HeldMoveButtons & MoveButtons.AnyDirection);

        // Same direction and not diagonal
        if (direction != DirectionFlag.None &&
            (ent.Comp.Direction & direction) == direction &&
            (direction & (direction - 1)) == DirectionFlag.None)
        {
            return;
        }

        // TODO RMC14 it seems this if block doesn't do anything, and I don't know what it was meant to do
        if (ent.Comp.Direction != DirectionFlag.None)
        {
            var perpendiculars = ent.Comp.Direction.AsDir().GetPerpendiculars();
            var isPerpendicular = ent.Comp.Direction == perpendiculars.First.AsFlag() ||
                                  ent.Comp.Direction == perpendiculars.Second.AsFlag();

            if (isPerpendicular &&
                (ent.Comp.Deviated == DirectionFlag.None || ent.Comp.Deviated == direction))
            {
                ent.Comp.Deviated = direction;
                return;
            }
        }

        ResetCharging(ent);
        ent.Comp.Direction = direction;
        Dirty(ent);
    }

    private void OnActiveToggleChargingMove(Entity<ActiveXenoToggleChargingComponent> ent, ref MoveEvent args)
    {
        if (!_xenoToggleChargingQuery.TryComp(ent, out var charging))
            return;

        if (_rmcPulling.IsBeingPulled(ent.Owner, out _))
            return;

        if (!args.OldPosition.TryDistance(EntityManager, _transform, args.NewPosition, out var distance))
            return;

        var absDistance = Math.Abs(distance);
        ent.Comp.Distance += absDistance;
        ent.Comp.LastMovedAt = _timing.CurTime;
        Dirty(ent);

        if (_inputMoverQuery.TryComp(ent, out var mover))
        {
            var lastRotation = ent.Comp.LastRelativeRotation;
            ent.Comp.LastRelativeRotation = mover.RelativeRotation;
            if (ent.Comp.LastRelativeRotation != lastRotation)
            {
                ResetStage(ent);
                return;
            }
        }

        if (ent.Comp.Deviated != DirectionFlag.None)
        {
            ent.Comp.DeviatedDistance += absDistance;
            if (ent.Comp.DeviatedDistance >= charging.MaxDeviation)
            {
                ResetCharging(ent);
                return;
            }
        }

        if (ent.Comp.Distance < charging.StepIncrement)
            return;

        ent.Comp.Steps += charging.StepIncrement;
        ent.Comp.Distance -= charging.StepIncrement;

        if (ent.Comp.Steps < charging.MinimumSteps)
            return;

        if (!_xenoPlasma.TryRemovePlasma(ent.Owner, charging.PlasmaPerStep))
        {
            ResetCharging(ent, false);
            return;
        }

        _rmcPulling.TryStopAllPullsFromAndOn(ent);
        if (ent.Comp.Stage == charging.MaxStage - 1 &&
            charging.Emote is { } emote)
        {
            _rmcEmote.TryEmoteWithChat(ent, emote, cooldown: charging.EmoteCooldown);
        }

        ent.Comp.Stage = Math.Min(charging.MaxStage, ent.Comp.Stage + 1);
        ent.Comp.SoundSteps += charging.StepIncrement;

        if (ent.Comp.Stage == 1 || ent.Comp.SoundSteps >= charging.SoundEvery)
        {
            ent.Comp.SoundSteps = 0;
            if (_timing.InSimulation)
                _audio.PlayPredicted(charging.Sound, ent, ent);
        }

        Dirty(ent);
        _movementSpeed.RefreshMovementSpeedModifiers(ent);
    }

    private void OnActiveToggleChargingCollide(Entity<ActiveXenoToggleChargingComponent> ent,
        ref StartCollideEvent args)
    {
        if (Math.Abs(ent.Comp.Steps - 1) < 0.001)
            return;

        // Ignore non-hard collisions if they don't involve mob collision fixtures.
        if ((!args.OurFixture.Hard || !args.OtherFixture.Hard)
            && ((int)args.OurFixture.CollisionMask & (int)CollisionGroup.MobCollision) == 0)
            return;

        // Value between -1 and 1, that indicates how "ahead" of the charger the collision must be to register.
        // Negative values allow hits that are more behind. Positive values prevent hits that are more ahead.
        // 0 allows hits against things that are perfectly parallel, and disallows hits even slightly behind.
        var leeway = 0d;
        Vector2 toContact;
        if (args.PointCount > 0)
        {
            // hard contact is geometry-aware
            toContact = args.WorldPoints[0] - _transform.GetWorldPosition(ent);
            leeway = _hardCollsionLeeway;
        }
        else
        {
            // soft contact only cares about origins
            toContact = _transform.GetWorldPosition(args.OtherEntity) - _transform.GetWorldPosition(ent);
        }
        // Ignore collision if moving away from the collision point,
        // allowing some leeway in either direction.
        if (!toContact.IsLengthZero() && ent.Comp.Direction != DirectionFlag.None
            && Vector2.Dot(ent.Comp.Direction.AsDir().ToVec(), toContact.Normalized()) < leeway)
            return;

        _hit.Add((ent, args.OtherEntity));
    }

    private void OnActiveToggleChargingMobStateChanged(Entity<ActiveXenoToggleChargingComponent> ent,
        ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Alive)
            return;

        ResetCharging(ent);

        if (_timing.ApplyingState)
            return;

        RemComp<ActiveXenoToggleChargingComponent>(ent);
    }

    private void ResetCharging(Entity<ActiveXenoToggleChargingComponent> xeno, bool resetInput = true)
    {
        ResetStage(xeno);

        if (xeno.Comp.DeviatedDistance == 0 && (!resetInput || xeno.Comp.Direction == DirectionFlag.None))
            return;

        xeno.Comp.DeviatedDistance = 0;

        if (resetInput)
            xeno.Comp.Direction = DirectionFlag.None;

        Dirty(xeno);
        _movementSpeed.RefreshMovementSpeedModifiers(xeno);
    }

    private void ResetStage(Entity<ActiveXenoToggleChargingComponent> xeno)
    {
        if (xeno.Comp.Steps == 0 && xeno.Comp.SoundSteps == 0 && xeno.Comp.Stage == 0)
            return;

        xeno.Comp.Steps = 0;
        xeno.Comp.SoundSteps = 0;
        xeno.Comp.Stage = 0;

        Dirty(xeno);
        _movementSpeed.RefreshMovementSpeedModifiers(xeno);
    }

    private void IncrementStages(Entity<ActiveXenoToggleChargingComponent> ent, int increment)
    {
        ent.Comp.Stage = Math.Max(0, ent.Comp.Stage + increment);

        if (_xenoToggleChargingQuery.TryComp(ent, out var charging))
            ent.Comp.Stage = Math.Min(charging.MaxStage, ent.Comp.Stage);

        Dirty(ent);
        _movementSpeed.RefreshMovementSpeedModifiers(ent);
    }

    private DirectionFlag GetHeldButton(EntityUid mover, MoveButtons button)
    {
        if (!TryComp(mover, out InputMoverComponent? moverComp))
            return DirectionFlag.None;

        var parentRotation = _moverController.GetParentGridAngle(moverComp);
        var total = _moverController.DirVecForButtons(button);
        var wishDir = _relativeMovement ? parentRotation.RotateVec(total) : total;
        return wishDir.GetDir().AsFlag();
    }

    private bool TryDefaultStructureCollide(Entity<ActiveXenoToggleChargingComponent> crusher, EntityUid target)
    {
        if (HasComp<MobStateComponent>(target))
            return false;

        if (!TryComp(target, out DamageableComponent? _))
            return false;

        if (!TryComp(crusher, out XenoToggleChargingDefaultCollideComponent? defaults))
            return false;

        var stage = crusher.Comp.Stage;
        if (stage <= 0)
            return false;

        if (!_xenoToggleChargingQuery.TryComp(crusher, out var chargingComp))
            return false;

        if (_net.IsServer)
        {
            var mult = stage >= chargingComp.MaxStage
                ? defaults.MaxStageDamageMultiplier
                : 1f;

            DamageSpecifier damage;
            if (HasComp<BarricadeComponent>(target))
                damage = defaults.BarricadeDamagePerStage;
            else if (HasComp<MobStateComponent>(target))
                damage = defaults.DamagePerStage;
            else
                damage = defaults.StructureDamagePerStage;

            var popupString = Loc.GetString("rmc-xeno-charge-smashes", ("xeno", crusher), ("target", target));
            var popupFallbackLocation = Transform(target).Coordinates;

            _damageable.TryChangeDamage(target, damage * stage * mult, shouldIgnoreClawLogic: true, origin: crusher, tool: crusher);

            // Target may have been deleted by the damage call
            if (!TerminatingOrDeleted(target))
            {
                _popup.PopupEntity(popupString, target, PopupType.SmallCaution);
                _audio.PlayPvs(defaults.Sound, target);
            }
            else
            {
                _popup.PopupCoordinates(popupString, popupFallbackLocation, PopupType.SmallCaution);
                _audio.PlayPvs(defaults.Sound, popupFallbackLocation);
            }
        }

        ResetCharging(crusher, false);
        return true;
    }

    public override void Update(float frameTime)
    {
        var time = _timing.CurTime;
        try
        {
            foreach (var hit in _hit)
            {
                if (TerminatingOrDeleted(hit.Crusher) || TerminatingOrDeleted(hit.Target))
                    continue;

                if (_xenoToggleChargingRecentlyHitQuery.TryComp(hit.Target, out var recently) &&
                    time < recently.LastHitAt + recently.Cooldown)
                {
                    continue;
                }

                var ev = new XenoToggleChargingCollideEvent(hit.Crusher);
                RaiseLocalEvent(hit.Target, ref ev);

                if (!ev.Handled)
                    ev.Handled = TryDefaultStructureCollide(hit.Crusher, hit.Target);

                if (ev.Handled)
                {
                    if (!TerminatingOrDeleted(hit.Target))
                    {
                        recently = EnsureComp<XenoToggleChargingRecentlyHitComponent>(hit.Target);
                        recently.LastHitAt = time;
                        Dirty(hit.Target, recently);
                    }

                    if (hit.Crusher.Comp.Stage == 0)
                    {
                        hit.Crusher.Comp.Steps = 0;
                        Dirty(hit.Crusher);
                    }
                }
            }
        }
        finally
        {
            _hit.Clear();
        }

        var query =
            EntityQueryEnumerator<ActiveXenoToggleChargingComponent, XenoToggleChargingComponent, PhysicsComponent>();
        while (query.MoveNext(out var uid, out var active, out var charging, out var physics))
        {
            if (physics.BodyStatus == BodyStatus.InAir)
                ResetCharging((uid, active));
            else if (time >= active.LastMovedAt + charging.LastMovedGrace)
                ResetCharging((uid, active), false);
        }
    }
}
