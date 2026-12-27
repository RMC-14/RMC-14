using Content.Shared._RMC14.Deafness;
using Content.Shared._RMC14.Explosion;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Movement;
using Content.Shared._RMC14.Pulling;
using Content.Shared._RMC14.Slow;
using Content.Shared._RMC14.Stamina;
using Content.Shared._RMC14.Weapons.Ranged.Prediction;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared.Coordinates;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Flash;
using Content.Shared.Interaction;
using Content.Shared.Pointing;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Speech.Muting;
using Content.Shared.Standing;
using Content.Shared.StatusEffect;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Whitelist;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using System.Numerics;

namespace Content.Shared._RMC14.Stun;

public sealed partial class RMCSizeStunSystem : EntitySystem
{
    private const double DazedMultiplierSmallXeno = 0.7;
    private const double DazedMultiplierBigXeno = 1.2;
    private static readonly ProtoId<StatusEffectPrototype> KnockedOut = "Unconscious";

    [Dependency] private RMCDazedSystem _dazed = default!;
    [Dependency] private EntityLookupSystem _entityLookup = default!;
    [Dependency] private EntityWhitelistSystem _entityWhitelist = default!;
    [Dependency] private SharedFlashSystem _flash = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedRMCLagCompensationSystem _rmcLag = default!;
    [Dependency] private RMCPullingSystem _rmcPulling = default!;
    [Dependency] private RMCSlowSystem _slow = default!;
    [Dependency] private RMCStaminaSystem _stamina = default!;
    [Dependency] private StandingStateSystem _stand = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly HashSet<Entity<MarineComponent>> _marines = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RMCStunOnHitComponent, MapInitEvent>(OnSizeStunMapInit);
        SubscribeLocalEvent<RMCStunOnHitComponent, ProjectileHitEvent>(OnHit);
        SubscribeLocalEvent<RMCStunOnHitComponent, RMCTriggerEvent>(OnTrigger);

        SubscribeLocalEvent<RMCStunOnTriggerComponent, RMCTriggerEvent>(OnStunOnTrigger);

        SubscribeLocalEvent<RMCUnconsciousComponent, ComponentStartup>(OnUnconsciousStart);
        SubscribeLocalEvent<RMCUnconsciousComponent, ComponentRemove>(OnUnconsciousEnd);
        SubscribeLocalEvent<RMCUnconsciousComponent, StatusEffectEndedEvent>(OnUnconsciousUpdate);
        SubscribeLocalEvent<RMCUnconsciousComponent, PointAttemptEvent>(OnUnconsciousPointAttempt);
        SubscribeLocalEvent<RMCUnconsciousComponent, StandAttemptEvent>(OnUnconsciousStandAttempt);

        SubscribeLocalEvent<RMCKnockOutOnCollideComponent, ProjectileHitEvent>(OnKnockOutCollideProjectileHit);
        SubscribeLocalEvent<RMCKnockOutOnCollideComponent, ThrowDoHitEvent>(OnKnockOutCollideThrowHit);
    }

    public bool IsHumanoidSized(Entity<RMCSizeComponent> ent)
    {
        return ent.Comp.Size <= RMCSizes.Humanoid;
    }
    public bool IsHumanoidSized(RMCSizes size)
    {
        return size <= RMCSizes.Humanoid;
    }

    public bool IsXenoSized(Entity<RMCSizeComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        return ent.Comp.Size >= RMCSizes.VerySmallXeno;
    }

    public bool IsXenoSized(RMCSizes size)
    {
        return size >= RMCSizes.VerySmallXeno;
    }

    public bool TryGetSize(EntityUid ent, out RMCSizes size)
    {
        size = default;
        if (!TryComp(ent, out RMCSizeComponent? sizeComp))
            return false;

        size = sizeComp.Size;
        return true;
    }

    private void OnSizeStunMapInit(Entity<RMCStunOnHitComponent> projectile, ref MapInitEvent args)
    {
        projectile.Comp.ShotFrom = _transform.GetMapCoordinates(projectile.Owner);
        Dirty(projectile);
    }

    private void OnHit(Entity<RMCStunOnHitComponent> bullet, ref ProjectileHitEvent args)
    {
        if (bullet.Comp.ShotFrom == null)
            return;

        if (_stand.IsDown(args.Target) || HasComp<XenoRestingComponent>(args.Target))
            return;

        if (!TryComp<RMCSizeComponent>(args.Target, out var size))
            return;

        Vector2 targetPos;

        if (_net.IsServer
            && TryComp(bullet, out PredictedProjectileServerComponent? predicted)
            && predicted.Shooter != null)
        {
            var compensatedCoords = _rmcLag.GetCoordinates(args.Target, predicted.Shooter);
            targetPos = _transform.ToWorldPosition(compensatedCoords);
        }
        else
        {
            targetPos = _transform.GetMoverCoordinates(args.Target).Position;
        }

        var distance = (targetPos - bullet.Comp.ShotFrom.Value.Position).Length();

        foreach (var stun in bullet.Comp.Stuns)
        {
            if (_entityWhitelist.IsWhitelistFail(stun.Whitelist, args.Target))
                continue;

            if (distance > stun.MaxRange)
                return;

            KnockBack(args.Target, bullet.Comp.ShotFrom, stun.KnockBackPowerMin, stun.KnockBackPowerMax, stun.KnockBackSpeed);

            if (_net.IsClient)
                return;

            // Multiply daze duration based on the size of the target
            var dazeMultiplier = 1.0;
            if (size.Size >= RMCSizes.Big)
                dazeMultiplier = DazedMultiplierBigXeno;
            else if (size.Size <= RMCSizes.SmallXeno && IsXenoSized((args.Target, size)))
                dazeMultiplier = DazedMultiplierSmallXeno;

            //Try to daze before the big size check, because big xenos can still be dazed.
            _dazed.TryDaze(args.Target, stun.DazeTime * dazeMultiplier);

            //Stun part
            if (IsXenoSized((args.Target, size)))
            {
                var stunTime = stun.StunTime;
                var superSlow = stun.SuperSlowTime;
                var slow = stun.SlowTime;

                if (stun.LosesEffectWithRange)
                {
                    stunTime -= TimeSpan.FromSeconds(distance / 50);
                    superSlow -= TimeSpan.FromSeconds(distance / 10);
                    slow -= TimeSpan.FromSeconds(distance / 5);
                }

                if (stun.SlowsEffectBigXenos || size.Size < RMCSizes.Big)
                    ApplyEffects(args.Target, stunTime, slow, superSlow);

                _popup.PopupEntity(Loc.GetString("rmc-xeno-stun-shaken"), args.Target, args.Target, PopupType.MediumCaution);
            }
            else
                _stamina.DoStaminaDamage(args.Target, args.Damage.GetTotal().Float());
        }
    }

    /// <summary>
    ///     Applies the effects from the component
    /// </summary>
    private void ApplyEffects(EntityUid uid, TimeSpan stun, TimeSpan slow, TimeSpan superSlow)
    {
        _slow.TrySlowdown(uid, slow);
        _slow.TrySuperSlowdown(uid, superSlow);

        // Don't paralyze if big
        if (!TryComp<RMCSizeComponent>(uid, out var size) || size.Size >= RMCSizes.Big)
            return;

        _stun.TryParalyze(uid, stun, true);
    }

    /// <summary>
    ///     Tries to knock back the target.
    /// </summary>
    public void KnockBack(EntityUid target, MapCoordinates? knockedBackFrom, float knockBackPowerMin = 1f, float knockBackPowerMax = 1f, float knockBackSpeed = 5f, bool ignoreSize = false)
    {
        if ((!TryComp<RMCSizeComponent>(target, out var size) || size.Size >= RMCSizes.Big) && !ignoreSize)
            return;

        if (knockedBackFrom == null)
            return;

        var vec = _transform.GetMoverCoordinates(target).Position - knockedBackFrom.Value.Position;
        if (vec.Length() != 0)
        {
            var knockBackPower = _random.NextFloat(knockBackPowerMin, knockBackPowerMax);
            var direction = vec.Normalized() * knockBackPower;

            // TODO RMC14: add camera shake when the effect is implemented.
            if (TryComp(target, out PhysicsComponent? physics))
            {
                _physics.SetLinearVelocity(target, Vector2.Zero, body: physics);
                _physics.SetAngularVelocity(target, 0f, body: physics);
            }

            _rmcPulling.TryStopPullsOn(target);
            _throwing.TryThrow(target, direction, knockBackSpeed, animated: false, playSound: false, compensateFriction: true);
        }
    }

    /// <summary>
    ///     Tries to stun a target near the entity when it is triggered.
    /// </summary>
    private void OnTrigger(Entity<RMCStunOnHitComponent> ent, ref RMCTriggerEvent args)
    {
        var moverCoordinates = _transform.GetMoverCoordinates(ent, Transform(ent));
        foreach (var stun in ent.Comp.Stuns)
        {
            var location = _entityLookup.GetEntitiesInRange<StatusEffectsComponent>(moverCoordinates, stun.StunArea);
            foreach (var target in location)
            {
                if (_entityWhitelist.IsWhitelistFail(stun.Whitelist, target))
                    continue;

                ApplyEffects(target, stun.StunTime, stun.SlowTime, stun.SuperSlowTime);
                KnockBack(target, ent.Comp.ShotFrom, stun.KnockBackPowerMin, stun.KnockBackPowerMax, stun.KnockBackSpeed);
                break;
            }
        }
    }

    private void OnStunOnTrigger(Entity<RMCStunOnTriggerComponent> ent, ref RMCTriggerEvent args)
    {
        if (_net.IsClient)
            return;

        _marines.Clear();
        _entityLookup.GetEntitiesInRange(ent.Owner.ToCoordinates(), ent.Comp.Range, _marines);
        foreach (var target in _marines)
        {
            if (ent.Comp.Filters != null)
            {
                var passedFilter = false;
                foreach (var filter in ent.Comp.Filters)
                {
                    if (_entityWhitelist.IsWhitelistFail(filter.Whitelist, target))
                        continue;

                    var probability = filter.Probability ?? ent.Comp.Probability;
                    var range = filter.Range ?? ent.Comp.Range;
                    var stun = filter.Stun ?? ent.Comp.Stun;
                    var flash = filter.Flash ?? ent.Comp.Flash;
                    var flashAdditionalStunTime = filter.FlashAdditionalStunTime ?? ent.Comp.FlashAdditionalStunTime;
                    var paralyze = filter.Paralyze ?? ent.Comp.Paralyze;
                    Stun(ent, target, args.User, probability, range, stun, flash, flashAdditionalStunTime, paralyze);
                    passedFilter = true;
                    break;
                }

                if (passedFilter)
                    continue;
            }

            Stun(
                ent,
                target,
                args.User,
                ent.Comp.Probability,
                ent.Comp.Range,
                ent.Comp.Stun,
                ent.Comp.Flash,
                ent.Comp.FlashAdditionalStunTime,
                ent.Comp.Paralyze
            );
        }

        args.Handled = true;
    }

    private void Stun(Entity<RMCStunOnTriggerComponent> ent, EntityUid target, EntityUid? user, float probability, float range, TimeSpan stun, TimeSpan flash, TimeSpan flashAdditionalStunTime, TimeSpan paralyze)
    {
        var coordinates = Transform(target).Coordinates;
        if (!_random.Prob(probability) || !_interaction.InRangeUnobstructed(ent, coordinates, range))
            return;

        if (_flash.Flash(target, user, ent, (float)flash.TotalMilliseconds, displayPopup: false))
        {
            stun += flashAdditionalStunTime;
            paralyze += flashAdditionalStunTime;
        }

        if (stun > TimeSpan.Zero)
        {
            _stun.TryStun(target, stun, true);
            _stun.TryKnockdown(target, stun, true);
        }

        if (paralyze > TimeSpan.Zero)
        {
            TryKnockOut(target, paralyze, true);
        }
    }

    //Equal to KnockOut/PARALYZE in parity
    public bool TryKnockOut(EntityUid uid, TimeSpan duration, bool refresh = true, StatusEffectsComponent? status = null)
    {
        if (duration <= TimeSpan.Zero)
            return false;

        if (!Resolve(uid, ref status, false))
            return false;

        if (!_status.TryAddStatusEffect<RMCUnconsciousComponent>(uid, KnockedOut, duration, refresh))
            return false;

        return true;
    }

    private void OnUnconsciousStart(Entity<RMCUnconsciousComponent> ent, ref ComponentStartup args)
    {
        //Applies stun, knockdown, blind, deafen, and mute
        //Note applies comps directly to not mess with other status effect timers
        EnsureComp<StunnedComponent>(ent);
        EnsureComp<KnockedDownComponent>(ent);
        EnsureComp<TemporaryBlindnessComponent>(ent);
        EnsureComp<MutedComponent>(ent);
        EnsureComp<DeafComponent>(ent);
    }

    private void OnUnconsciousEnd(Entity<RMCUnconsciousComponent> ent, ref ComponentRemove args)
    {
        var time = _timing.CurTime;
        if (!_status.TryGetTime(ent, "Stun", out var statusTime) || statusTime.Value.Item2 < time)
            RemCompDeferred<StunnedComponent>(ent);
        if (!_status.TryGetTime(ent, "KnockedDown", out statusTime) || statusTime.Value.Item2 < time)
            RemCompDeferred<KnockedDownComponent>(ent);
        if (!_status.TryGetTime(ent, "TemporaryBlindness", out statusTime) || statusTime.Value.Item2 < time)
            RemCompDeferred<TemporaryBlindnessComponent>(ent);
        if (!_status.TryGetTime(ent, "Muted", out statusTime) || statusTime.Value.Item2 < time)
            RemCompDeferred<MutedComponent>(ent);
        if (!_status.TryGetTime(ent, "Deaf", out statusTime) || statusTime.Value.Item2 < time)
            RemCompDeferred<DeafComponent>(ent);
    }

    private void OnUnconsciousUpdate(Entity<RMCUnconsciousComponent> ent, ref StatusEffectEndedEvent args)
    {
        if (!IsKnockedOut(ent))
            return;

        //Readd comps just in case they were removed by a status
        EnsureComp<StunnedComponent>(ent);
        EnsureComp<KnockedDownComponent>(ent);
        EnsureComp<TemporaryBlindnessComponent>(ent);
        EnsureComp<MutedComponent>(ent);
        EnsureComp<DeafComponent>(ent);
    }

    private void OnUnconsciousPointAttempt(Entity<RMCUnconsciousComponent> ent, ref PointAttemptEvent args)
    {
        if (!IsKnockedOut(ent))
            return;

        args.Cancel();
    }

    private void OnUnconsciousStandAttempt(Entity<RMCUnconsciousComponent> ent, ref StandAttemptEvent args)
    {
        if (ent.Comp.Running)
            args.Cancel();
    }

    private void OnKnockOutCollideProjectileHit(Entity<RMCKnockOutOnCollideComponent> ent, ref ProjectileHitEvent args)
    {
        TryKnockOut(args.Target, ent.Comp.ParalyzeTime);
    }

    private void OnKnockOutCollideThrowHit(Entity<RMCKnockOutOnCollideComponent> ent, ref ThrowDoHitEvent args)
    {
        TryKnockOut(args.Target, ent.Comp.ParalyzeTime);
    }

    public bool IsKnockedOut(EntityUid uid)
    {
        return _status.HasStatusEffect(uid, KnockedOut);
    }
}
