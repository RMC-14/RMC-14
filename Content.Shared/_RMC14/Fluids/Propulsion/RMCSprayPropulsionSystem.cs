using System.Numerics;
using Content.Shared._RMC14.Movement;
using Content.Shared._RMC14.Pulling;
using Content.Shared._RMC14.Weapons.Ranged.Flamer;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared.Administration.Logs;
using Content.Shared.Buckle;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.GameTicking;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Fluids.Propulsion;

public sealed class RMCSprayPropulsionSystem : EntitySystem
{
    [Dependency] private readonly ISharedAdminLogManager _adminLog = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedBuckleSystem _buckle = default!;
    [Dependency] private readonly DamageableSystem _damageable = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly ISharedPlayerManager _player = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly SharedRMCLagCompensationSystem _rmcLag = default!;
    [Dependency] private readonly RMCPullingSystem _rmcPulling = default!;
    [Dependency] private readonly StandingStateSystem _standing = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly SharedStutteringSystem _stuttering = default!;
    [Dependency] private readonly ThrowingSystem _throwing = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;

    private bool _logPrediction = false;

    private readonly List<(GameTick Tick, int Substep, PredictedCrashEvent Message, EntitySessionEventArgs Args)> _predictedCrashes = [];
    private bool _processingCrashes;

    /// <summary>
    ///     anything more than 60 degrees off from straight ahead just gets grazed
    /// </summary>
    private readonly double _crashAngleCos = Math.Cos(MathHelper.DegreesToRadians(60f));

    public override void Initialize()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<PhysicsUpdateBeforeSolveEvent>(OnBeforeSolve);
        SubscribeAllEvent<PredictedCrashEvent>(OnPredictedCrash);

        SubscribeLocalEvent<RMCSprayPropellantComponent, RMCSprayedEvent>(OnSprayed);
        SubscribeLocalEvent<RMCActiveSprayPropelledComponent, StartCollideEvent>(OnPropelledHit);
        SubscribeLocalEvent<RMCActiveSprayPropelledComponent, StopThrowEvent>(OnPropelledStop);
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        _predictedCrashes.Clear();
    }

    private void OnBeforeSolve(ref PhysicsUpdateBeforeSolveEvent ev)
    {
        var substep = _rmcLag.GetClientSubstep();
        var tick = _timing.CurTick;

        _processingCrashes = true;
        var write = 0;
        for (var read = 0; read < _predictedCrashes.Count; ++read)
        {
            var item = _predictedCrashes[read];
            if (item.Tick < tick - 1)
            {
                // delete and don't handle
                continue;
            }
            else if (item.Tick > tick || item.Tick == tick && item.Substep > substep)
            {
                // don't delete and don't handle
                _predictedCrashes[write] = item;
                ++write;
                continue;
            }
            else
            {
                var handled = HandlePredictedCrash(item.Message, item.Args);
                // delete only if handled
                if (handled)
                    continue;
                _predictedCrashes[write] = item;
                ++write;
            }
        }

        _predictedCrashes.RemoveRange(write, _predictedCrashes.Count - write);
        _processingCrashes = false;
    }

    private void OnPredictedCrash(PredictedCrashEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } riderEnt)
            return;

        if (GetEntity(msg.Propelled) is not { Valid: true } propelledEnt)
            return;

        if (msg.CrashTick > _timing.CurTick + 10)
        {
            // protection against naughty clients, or weird networking issues, or server is lagging bad.
            Log.Warning($"Discarding extremely early predicted crash message from '{args.SenderSession} for tick {msg.CrashTick}. Current tick is {_timing.CurTick}.");
            return;
        }

        if (!TryComp(propelledEnt, out RMCActiveSprayPropelledComponent? active)
            || !active.Running)
            return;

        if (!TryComp(propelledEnt, out RMCSprayPropellableComponent? propellable))
            return;

        if (active.Rider != riderEnt)
            return;

        if (_processingCrashes)
        {
            Log.Error("Trying to add more predicted crashes while processing predicted crashes!");
            return;
        }

        // the client found this hit partway through a substep but replays handle it at the start of one
        // so the client waits for the start of the next substep and the first pass and replays crash at the same point
        var tick = msg.CrashTick;
        var substep = msg.Substep;
        if (_net.IsClient && ++substep >= _rmcLag.GetSubsteps())
        {
            tick += 1;
            substep = 0;
        }

        _predictedCrashes.Add((tick, substep, msg, args));
    }

    private bool HandlePredictedCrash(PredictedCrashEvent msg, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } riderEnt)
            return true;

        if (GetEntity(msg.Propelled) is not { Valid: true } propelledEnt)
            return true;

        if (!TryComp(propelledEnt, out RMCActiveSprayPropelledComponent? active))
            return false; // might have simply not started yet, try again later.

        // a client cant claim a crash for a launch it never predicted
        if (active.Rider != riderEnt || !active.Predicted)
            return true;

        if (GetEntity(msg.Target) is not { Valid: true } target)
            return true;

        if (!TryComp(propelledEnt, out RMCSprayPropellableComponent? propellable)
            || !propellable.Running)
            return true;

        var substep = msg.Substep;
        if (substep < 0 || substep > _rmcLag.GetSubsteps())
        {
            Log.Warning($"Predicted crash from '{args.SenderSession}' contained out-of-range substep {substep}. Sanitizing it.");
            substep = Math.Clamp(substep, 0, _rmcLag.GetSubsteps());
        }

        var substepAdjustment = 0;
        // predicted hit message processed late, adjust the hit backwards to try and hit
        // note that late hits are always processed on substep 0, so we add the predicted substep to reduce how far back we have to go
        if (_timing.CurTick > msg.CrashTick)
        {
            substepAdjustment = -_rmcLag.GetSubsteps() + substep;
            if (_logPrediction)
                Log.Debug($"Predicted crash from '{args.SenderSession}' on tick {msg.CrashTick} substep {substep} but it's currently {_timing.CurTick}. Adjusting by {substepAdjustment}.");
        }

        if (_net.IsServer)
        {
            _rmcLag.SetLastRealTick(args.SenderSession.UserId, msg.LastRealTick);
            if (!_rmcLag.Collides(target, propelledEnt, args.SenderSession, substepAdjustment))
                return true;
        }

        if (_logPrediction)
        {
            TryComp(propelledEnt, out TransformComponent? propelledTransform);
            TryComp(target, out TransformComponent? targetTransform);
            Log.Debug($"""
                CONFIRMED CRASH HIT!!
                    CurTick:          {_timing.CurTick}
                    Substep:          {_rmcLag.GetClientSubstep()}
                    CrashTick:        {msg.CrashTick}
                    HitSubtick:       {msg.Substep}
                    LastRealTick:     {msg.LastRealTick}

                    In simulation?    {_timing.InSimulation}
                    ApplyingState?    {_timing.ApplyingState}
                    FirstTimePred?    {_timing.IsFirstTimePredicted}
                    Propelled Coords: {propelledTransform?.Coordinates}
                    Target Coords:    {targetTransform?.Coordinates}
                """);
        }

        Crash((propelledEnt, propellable), target);
        return true;
    }

    private void OnSprayed(Entity<RMCSprayPropellantComponent> ent, ref RMCSprayedEvent args)
    {
        // guns always say they hit the user so for them it doesnt mean you sprayed yourself
        if (args.HitUser && !HasComp<RMCSprayAmmoProviderComponent>(ent))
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
        Dirty(strap, propellable);

        var active = EnsureComp<RMCActiveSprayPropelledComponent>(strap);
        active.Rider = args.User;
        active.Direction = -args.Direction;
        active.CrashUntil = time + TimeSpan.FromSeconds(propellable.CrashDistance / propellable.Speed);
        active.Predicted = args.Predicted;
        Dirty(strap, active);

        _rmcPulling.TryStopPullsOn(strap);
        _physics.SetLinearVelocity(strap, Vector2.Zero, body: physics);
        _throwing.TryThrow(strap, active.Direction * propellable.Distance, propellable.Speed, animated: false, playSound: false, doSpin: false, predictedBy: active.Predicted ? args.User : null);
    }

    private void OnPropelledHit(Entity<RMCActiveSprayPropelledComponent> ent, ref StartCollideEvent args)
    {
        if (!args.OtherFixture.Hard || _timing.CurTime > ent.Comp.CrashUntil)
            return;

        if (!TryComp(ent, out RMCSprayPropellableComponent? propellable))
            return;

        var rider = ent.Comp.Rider;
        if (!TryComp(rider, out BuckleComponent? buckle) || buckle.BuckledTo != ent.Owner)
            return;

        var predicted = ent.Comp.Predicted;
        if (_net.IsClient && (!predicted || rider != _player.LocalEntity))
            return;

        var target = args.OtherEntity;
        if (!CanCrashInto(ent, args))
            return;

        if (_net.IsClient)
        {
            // the client crashes through the queue so it happens at the same point on the first pass and on replays
            var predictedEv = new PredictedCrashEvent(
                GetNetEntity(ent),
                GetNetEntity(target),
                _rmcLag.GetLastRealTick(null),
                _timing.CurTick,
                _rmcLag.GetClientSubstep());
            if (_timing.InPrediction && _timing.IsFirstTimePredicted)
            {
                if (_logPrediction)
                {
                    // Leap code causes this to spam the console a bit
                    TryComp(ent, out TransformComponent? propelledTransform);
                    TryComp(target, out TransformComponent? targetTransform);
                    Log.Debug($"""
                        SENDING PREDICTED CRASH HIT!!
                          CurTick:          {_timing.CurTick}
                          LastRealTick:     {_rmcLag.GetLastRealTick(null)}
                          Phys Substep:     {_rmcLag.GetCurrentSubstep()}
                          In simulation?    {_timing.InSimulation}
                          ApplyingState?    {_timing.ApplyingState}
                          FirstTimePred?    {_timing.IsFirstTimePredicted}
                          Substep:          {_rmcLag.GetClientSubstep()}
                          propelled Coords: {propelledTransform?.Coordinates}
                          Target Coords:    {targetTransform?.Coordinates}
                        """);
                }

                RaisePredictiveEvent(predictedEv);
            }

            return;
        }

        Crash((ent, propellable), target);
    }

    private void OnPropelledStop(Entity<RMCActiveSprayPropelledComponent> ent, ref StopThrowEvent args)
    {
        RemCompDeferred<RMCActiveSprayPropelledComponent>(ent);
    }

    private bool CanCrashInto(Entity<RMCActiveSprayPropelledComponent> ent, in StartCollideEvent args)
    {
        var target = args.OtherEntity;
        var position = _transform.GetWorldPosition(ent);
        Vector2 offset;
        double minCos;
        if (HasComp<MobStateComponent>(target))
        {
            if (_mobState.IsDead(target) || _standing.IsDown(target) || HasComp<XenoRestingComponent>(target))
                return false;

            // mobs only touch the throw fixture which has no contact points so go off their middle
            // and count anything in front of you since theyre easy to miss otherwise
            offset = _transform.GetWorldPosition(target) - position;
            minCos = 0;
        }
        else
        {
            // only the chairs own hard fixture gets stopped by things and it has real contact points
            if (!args.OurFixture.Hard || args.PointCount == 0)
                return false;

            offset = args.WorldPoints[0] - position;
            minCos = _crashAngleCos;
        }

        // walls you start next to or slide along dont count
        return offset == Vector2.Zero || Vector2.Dot(Vector2.Normalize(offset), ent.Comp.Direction) > minCos;
    }

    private void Crash(Entity<RMCSprayPropellableComponent> strap, EntityUid target)
    {
        if (!TryComp(strap, out RMCActiveSprayPropelledComponent? active)
            || !active.Running)
            return;

        if (TryComp(strap, out PhysicsComponent? physics))
        {
            _physics.SetLinearVelocity(strap, Vector2.Zero, body: physics);
            _physics.SetBodyStatus(strap, physics, BodyStatus.OnGround);
        }

        // null means the server plays these for the rider too
        EntityUid? predictedBy = active.Predicted ? active.Rider : null;
        _buckle.Unbuckle(active.Rider, predictedBy);
        _audio.PlayPredicted(strap.Comp.CrashSound, strap, predictedBy);
        _adminLog.Add(LogType.ThrowHit,
            LogImpact.Medium,
            $"{ToPrettyString(active.Rider):rider} crashed {ToPrettyString(strap):strap} into {ToPrettyString(target):target}");

        ApplyCrashEffects(strap, target, active.Rider, active.Direction, predictedBy);

        RemCompDeferred<RMCActiveSprayPropelledComponent>(strap);
    }

    private void ApplyCrashEffects(Entity<RMCSprayPropellableComponent> strap, EntityUid target, EntityUid rider, Vector2 direction, EntityUid? predictedBy = null)
    {
        // walls and stuff already get a popup from slamming into them
        if (HasComp<MobStateComponent>(target))
        {
            // names are worked out per viewer so xenos only ever see host
            var selfMsg = Loc.GetString("rmc-spray-propulsion-crash-self", ("target", Identity.Name(target, EntityManager, rider)));
            if (predictedBy == rider)
                _popup.PopupClient(selfMsg, rider, rider, PopupType.MediumCaution);
            else if (_net.IsServer)
                _popup.PopupEntity(selfMsg, rider, rider, PopupType.MediumCaution);

            if (_net.IsServer)
            {
                foreach (var session in Filter.PvsExcept(rider).Recipients)
                {
                    if (session.AttachedEntity is not { } viewer)
                        continue;

                    var msg = Loc.GetString("rmc-spray-propulsion-crash",
                        ("rider", Identity.Name(rider, EntityManager, viewer)),
                        ("target", Identity.Name(target, EntityManager, viewer)));
                    _popup.PopupEntity(msg, rider, viewer, PopupType.MediumCaution);
                }
            }

            if (_net.IsServer && !HasComp<XenoComponent>(target))
            {
                _damageable.TryChangeDamage(target, strap.Comp.CrashDamage, true, origin: rider, tool: strap);
                _stun.TryParalyze(target, strap.Comp.CrashStun, true);
                _stuttering.DoStutter(target, strap.Comp.CrashStutter, true);
            }
        }

        _damageable.TryChangeDamage(rider, strap.Comp.CrashDamage, true, origin: rider, tool: strap);
        _stun.TryParalyze(rider, strap.Comp.CrashStun, true);
        _stuttering.DoStutter(rider, strap.Comp.CrashStutter, true);

        _throwing.TryThrow(rider,
            direction * strap.Comp.CrashThrowDistance,
            strap.Comp.CrashThrowSpeed,
            animated: false,
            playSound: false,
            doSpin: false,
            compensateFriction: true,
            predictedBy: predictedBy);
    }
}

[Serializable, NetSerializable]
public sealed class PredictedCrashEvent(NetEntity propelled, NetEntity target, GameTick lastRealTick, GameTick crashTick, int substep = 0) : EntityEventArgs
{
    public readonly NetEntity Propelled = propelled;
    public readonly NetEntity Target = target;
    public readonly GameTick LastRealTick = lastRealTick;
    public readonly GameTick CrashTick = crashTick;
    public readonly int Substep = substep;
}
