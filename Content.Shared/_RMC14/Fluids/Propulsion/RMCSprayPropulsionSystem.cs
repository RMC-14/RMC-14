using System.Numerics;
using Content.Shared._RMC14.Pulling;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Administration.Logs;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Fluids.Propulsion;

// sprays are not predicted, so all of this only ever runs on the server
public sealed class RMCSprayPropulsionSystem : EntitySystem
{
    [Dependency] private readonly ISharedAdminLogManager _adminLog = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedBuckleSystem _buckle = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly RMCPullingSystem _rmcPulling = default!;
    [Dependency] private readonly StandingStateSystem _standing = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly SharedStutteringSystem _stuttering = default!;
    [Dependency] private readonly ThrowingSystem _throwing = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    /// <summary>
    ///     Obstacles further than 60 degrees from straight ahead are grazed instead of crashed into.
    /// </summary>
    private const float CrashAngleCos = 0.5f;

    public override void Initialize()
    {
        SubscribeLocalEvent<RMCSprayPropellantComponent, RMCSprayedEvent>(OnSprayed);
        SubscribeLocalEvent<RMCActiveSprayPropelledComponent, ThrowDoHitEvent>(OnPropelledHit);
        SubscribeLocalEvent<RMCActiveSprayPropelledComponent, StopThrowEvent>(OnPropelledStop);
    }

    private void OnSprayed(Entity<RMCSprayPropellantComponent> ent, ref RMCSprayedEvent args)
    {
        if (args.HitUser)
            return;

        if (!TryComp(args.User, out BuckleComponent? buckle) ||
            buckle.BuckledTo is not { } strap ||
            !TryComp(strap, out RMCSprayPropellableComponent? propellable) ||
            !TryComp(strap, out PhysicsComponent? physics))
        {
            return;
        }

        var time = _timing.CurTime;
        if (time < propellable.NextPropel)
            return;

        propellable.NextPropel = time + propellable.Cooldown;

        var direction = -args.Direction;
        var active = EnsureComp<RMCActiveSprayPropelledComponent>(strap);
        active.Rider = args.User;
        active.Direction = direction;
        active.CrashUntil = time + TimeSpan.FromSeconds(propellable.CrashDistance / propellable.Speed);

        _rmcPulling.TryStopPullsOn(strap);
        _physics.SetLinearVelocity(strap, Vector2.Zero, body: physics);
        _throwing.TryThrow(strap, direction * propellable.Distance, propellable.Speed, animated: false, playSound: false, doSpin: false);
    }

    private void OnPropelledHit(Entity<RMCActiveSprayPropelledComponent> ent, ref ThrowDoHitEvent args)
    {
        if (_timing.CurTime > ent.Comp.CrashUntil)
            return;

        if (!TryComp(ent, out RMCSprayPropellableComponent? propellable))
            return;

        var rider = ent.Comp.Rider;
        if (!TryComp(rider, out BuckleComponent? buckle) || buckle.BuckledTo != ent.Owner)
            return;

        if (!CanCrashInto(ent, args.Target))
            return;

        Crash((ent, propellable), rider, args.Target, ent.Comp.Direction);
    }

    private void OnPropelledStop(Entity<RMCActiveSprayPropelledComponent> ent, ref StopThrowEvent args)
    {
        RemCompDeferred<RMCActiveSprayPropelledComponent>(ent);
    }

    private bool CanCrashInto(Entity<RMCActiveSprayPropelledComponent> ent, EntityUid target)
    {
        var position = _transform.GetWorldPosition(ent);
        Vector2 point;
        if (HasComp<MobStateComponent>(target))
        {
            if (_mobState.IsDead(target) || _standing.IsDown(target))
                return false;

            point = _transform.GetWorldPosition(target);
        }
        else
        {
            // thrown entities also hit things that would not actually stop them
            if (!_physics.IsHardCollidable(ent.Owner, target))
                return false;

            point = _lookup.GetWorldAABB(target).ClosestPoint(position);
        }

        // walls that it starts next to or slides along should not count
        var offset = point - position;
        return offset == Vector2.Zero || Vector2.Dot(Vector2.Normalize(offset), ent.Comp.Direction) > CrashAngleCos;
    }

    private void Crash(Entity<RMCSprayPropellableComponent> strap, EntityUid rider, EntityUid target, Vector2 direction)
    {
        RemCompDeferred<RMCActiveSprayPropelledComponent>(strap);

        if (TryComp(strap, out PhysicsComponent? physics))
        {
            _physics.SetLinearVelocity(strap, Vector2.Zero, body: physics);
            _physics.SetBodyStatus(strap, physics, BodyStatus.OnGround);
        }

        _buckle.Unbuckle(rider, null);

        var msg = Loc.GetString("rmc-spray-propulsion-crash",
            ("rider", Identity.Entity(rider, EntityManager)),
            ("target", Identity.Entity(target, EntityManager)));
        _popup.PopupEntity(msg, rider, PopupType.MediumCaution);
        _audio.PlayPvs(strap.Comp.CrashSound, strap);
        _adminLog.Add(LogType.ThrowHit,
            LogImpact.Medium,
            $"{ToPrettyString(rider):rider} crashed {ToPrettyString(strap):strap} into {ToPrettyString(target):target}");

        ApplyCrashEffects(strap, rider, rider);
        if (HasComp<MobStateComponent>(target) && !HasComp<XenoComponent>(target))
            ApplyCrashEffects(strap, target, rider);

        _throwing.TryThrow(rider,
            direction * strap.Comp.CrashThrowDistance,
            strap.Comp.CrashThrowSpeed,
            animated: false,
            playSound: false,
            doSpin: false,
            compensateFriction: true);
    }

    private void ApplyCrashEffects(Entity<RMCSprayPropellableComponent> strap, EntityUid target, EntityUid rider)
    {
        _damageable.TryChangeDamage(target, strap.Comp.CrashDamage, true, origin: rider, tool: strap);
        _stun.TryParalyze(target, strap.Comp.CrashStun, true);
        _stuttering.DoStutter(target, strap.Comp.CrashStutter, true);
    }
}
