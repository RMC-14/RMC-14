using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Shared._RMC14.Armor;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Fortify;
using Content.Shared.Buckle.Components;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Movement.Components;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Vehicle.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Physics;
using Robust.Shared.Player;

namespace Content.Shared._RMC14.Vehicle;

public sealed partial class GridVehicleMoverSystem
{
    private const float FortifiedLightSlowFactor = 1f / 3f;
    private const float MinBumpThrowSpeed = 2f;
    private const float BumpThrowSpeedFactor = 1.3f;
    private const float BumpThrowSpeedBase = 1f;
    private const float BumpSideMargin = 0.1f;
    private const float BumpCarryFactor = 1.1f;
    private const float BumpSideTieEpsilon = 0.05f;
    private const float BumpSlowdownEaseTime = 0.15f;
    private const float BumpSettleTimeConstants = 3f;
    private const float MinBumpFriction = 1f;
    // smaller than normal push skin so fortified cant be pressed into walls
    private const float FortifiedPushWallSkin = 0.02f;
    private const float ReanchorOverlapSkin = 0.1f;
    private const float LeavingDepthTolerance = 0.00002f;
    private static readonly TimeSpan FortifiedPushTime = TimeSpan.FromSeconds(0.3);
    private static readonly TimeSpan PassOverTime = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan BumpedGrace = TimeSpan.FromSeconds(0.05);
    private static readonly TimeSpan BumpHistoryLifetime = TimeSpan.FromSeconds(10);

    private float _tileFriction;

    private enum MobBumpKind : byte
    {
        Block,
        Push,
        PassThrough,
    }

    private enum MobBumpPush : byte
    {
        None,
        Forward,
        Aside,
    }

    private enum MobBumpMessage : byte
    {
        None,
        Halt,
        Slow,
        FortifiedPush,
        Ram,
    }

    private readonly record struct MobBump(
        MobBumpKind Kind,
        MobBumpPush Push = MobBumpPush.None,
        MobBumpMessage Message = MobBumpMessage.None,
        bool Trample = false,
        bool MomentumPenalty = false,
        float SpeedMultiplier = 1f,
        bool RamsVehicle = false,
        bool Snowplow = false);

    private readonly record struct RamHardpoints(
        Entity<VehicleSnowplowAttachmentComponent>? Snowplow,
        float TrampleBonus);

    private readonly Dictionary<(EntityUid Vehicle, EntityUid Mob), TimeSpan> _lastMobBump = new();
    private readonly List<(EntityUid Vehicle, EntityUid Mob)> _staleMobBumps = new();
    private readonly List<EntityUid> _installedHardpoints = new();

    private CollisionHandlingResult HandleMobBump(
        EntityUid vehicle,
        GridVehicleMoverComponent mover,
        EntityUid grid,
        Vector2 vehicleWorldPosition,
        MapId mapId,
        EntityUid mob,
        Box2 vehicleAabb,
        Box2 targetAabb,
        Box2 collisionAabb,
        float clearance,
        Vector2i travel,
        bool turning,
        bool applyEffects,
        bool debug,
        HashSet<EntityUid>? blockers,
        float wheelDamage,
        ref bool playedCollisionSound)
    {
        var vehicleMove = GetVehicleMoveDelta(grid, vehicleWorldPosition, mapId, mover);

        // mob under the vehicle is only thrown out once its center is no longer covered
        if (TryComp(mob, out VehicleSqueezingUnderComponent? squeezing) && squeezing.Vehicle == vehicle)
        {
            if (applyEffects &&
                !_physics.GetWorldAABB(vehicle).Contains(_transform.GetWorldPosition(mob)) &&
                TryGetMobPushOut(vehicle, mob, vehicleAabb, targetAabb, vehicleMove, out var squeezeOut))
            {
                ThrowBumpedMob(vehicle, mover, mob, squeezeOut, true);
            }

            return CollisionHandlingResult.Continue;
        }

        var bump = GetMobBump(vehicle, mover, mob, travel);
        var isXeno = HasComp<XenoComponent>(mob);

        // turning has no travel direction, so mobs are pushed out of the rotated hull instead
        if (turning || travel == Vector2i.Zero)
        {
            if (bump.Kind == MobBumpKind.PassThrough)
                return CollisionHandlingResult.Continue;

            if (bump.Kind != MobBumpKind.Block)
            {
                if (!applyEffects)
                    return CollisionHandlingResult.Continue;

                if (bump.Push == MobBumpPush.Forward)
                {
                    // fortified mobs are moved directly, throw would let vehicle drive into them
                    if (TryGetMobPush(vehicle, mob, vehicleAabb, targetAabb, vehicleMove, out var pushTarget, FortifiedPushWallSkin))
                    {
                        PlayMobCollisionSound(vehicle, ref playedCollisionSound);
                        MoveFortifiedMob(vehicle, mob, pushTarget);
                        return CollisionHandlingResult.Continue;
                    }
                }
                else if (TryGetMobPushOut(vehicle, mob, vehicleAabb, targetAabb, vehicleMove, out var pushOut))
                {
                    PlayMobCollisionSound(vehicle, ref playedCollisionSound);
                    ThrowBumpedMob(vehicle, mover, mob, pushOut, true);
                    return CollisionHandlingResult.Continue;
                }

                if (!isXeno)
                {
                    PassOverMob(vehicle, mob);
                    return CollisionHandlingResult.Continue;
                }
            }

            AddBlockingCollision(vehicle, mob, collisionAabb, targetAabb, clearance, mapId, debug, blockers);
            return CollisionHandlingResult.Blocked;
        }

        // sideways movement never pushes xenos
        if (bump.Kind == MobBumpKind.Block ||
            isXeno && bump.Kind == MobBumpKind.Push && IsLateralVehicleMove(grid, travel, vehicleMove))
        {
            // never block moves that back out of a mob we already overlap
            if (IsLeavingMob(vehicleAabb, targetAabb, vehicleMove))
                return CollisionHandlingResult.Continue;

            if (applyEffects && bump.Kind == MobBumpKind.Block)
            {
                if (!bump.RamsVehicle)
                    PlayMobCollisionSound(vehicle, ref playedCollisionSound);

                if (!_net.IsClient && TryStartMobBumpCooldown(vehicle, mob))
                {
                    if (!bump.RamsVehicle)
                        ApplyWheelCollisionDamage(vehicle, mover, wheelDamage);

                    ApplyMobBumpEffects(vehicle, mob, bump, default, ref playedCollisionSound);
                }
            }

            AddBlockingCollision(vehicle, mob, collisionAabb, targetAabb, clearance, mapId, debug, blockers);
            return CollisionHandlingResult.Blocked;
        }

        if (!applyEffects)
            return CollisionHandlingResult.Continue;

        var hardpoints = bump.Snowplow || bump.Trample ? GetRamHardpoints(vehicle) : default;
        // fortified cant be thrown by the snowplow
        var snowplow = bump.Snowplow && bump.Push != MobBumpPush.Forward
            ? GetSnowplowThrow(vehicle, mover, hardpoints)
            : Vector2.Zero;

        if (bump.Kind == MobBumpKind.PassThrough)
        {
            if (!_net.IsClient && TryStartMobBumpCooldown(vehicle, mob))
            {
                ThrowBumpedMob(vehicle, mover, mob, snowplow, false);
                ApplyMobBumpEffects(vehicle, mob, bump, hardpoints, ref playedCollisionSound);
            }

            return CollisionHandlingResult.Continue;
        }

        var pushed = bump.Push == MobBumpPush.Forward
            ? TryPushFortifiedMob(vehicle, mob, travel, vehicleAabb, targetAabb)
            : TryPushBumpedMob(vehicle, mover, mob, travel, vehicleAabb, targetAabb, snowplow);

        if (!pushed)
        {
            if (isXeno && IsLeavingMob(vehicleAabb, targetAabb, vehicleMove))
                return CollisionHandlingResult.Continue;

            PlayMobCollisionSound(vehicle, ref playedCollisionSound);

            if (!_net.IsClient && TryStartMobBumpCooldown(vehicle, mob))
            {
                ThrowBumpedMob(vehicle, mover, mob, snowplow, false);
                if (isXeno)
                    ApplyWheelCollisionDamage(vehicle, mover, wheelDamage);

                ApplyMobBumpEffects(vehicle, mob, bump, hardpoints, ref playedCollisionSound);
            }

            if (!isXeno)
            {
                PassOverMob(vehicle, mob);
                return CollisionHandlingResult.Continue;
            }

            AddBlockingCollision(vehicle, mob, collisionAabb, targetAabb, clearance, mapId, debug, blockers);
            return CollisionHandlingResult.Blocked;
        }

        PlayMobCollisionSound(vehicle, ref playedCollisionSound);

        // only slow the vehicle down if the mob was actually pushed
        var speedMultiplier = bump.SpeedMultiplier;
        if (bump.MomentumPenalty && TryComp(vehicle, out VehicleRamComponent? ram))
            speedMultiplier *= ram.MomentumPenalty;

        if (speedMultiplier < 1f && TryStartBumpSlowdown(vehicle, mob))
        {
            mover.PendingBumpSlowdown *= speedMultiplier;
            Dirty(vehicle, mover);
        }

        if (!_net.IsClient && TryStartMobBumpCooldown(vehicle, mob))
            ApplyMobBumpEffects(vehicle, mob, bump, hardpoints, ref playedCollisionSound);

        return CollisionHandlingResult.Continue;
    }

    private MobBump GetMobBump(EntityUid vehicle, GridVehicleMoverComponent mover, EntityUid mob, Vector2i travel)
    {
        if (!HasComp<XenoComponent>(mob))
        {
            // humans never stop a vehicle
            return IsMobIncapacitated(mob)
                ? new MobBump(MobBumpKind.PassThrough, Message: MobBumpMessage.Ram)
                : new MobBump(MobBumpKind.Push, MobBumpPush.Aside, MobBumpMessage.Ram);
        }

        if (mover.XenoBlockMinimumSize is not { } anchorSize || !_size.TryGetSize(mob, out var size))
            return new MobBump(MobBumpKind.Block);

        var weight = mover.WeightClass;
        var incapacitated = IsMobIncapacitated(mob);

        if (_fortify.IsFortified(mob))
        {
            return weight switch
            {
                VehicleWeightClass.Weak => new MobBump(MobBumpKind.Block, Message: MobBumpMessage.Halt),
                VehicleWeightClass.Light => new MobBump(
                    MobBumpKind.Push,
                    MobBumpPush.Forward,
                    MobBumpMessage.Slow,
                    SpeedMultiplier: FortifiedLightSlowFactor),
                _ when incapacitated => new MobBump(MobBumpKind.Block),
                _ => new MobBump(MobBumpKind.Push, MobBumpPush.Forward, MobBumpMessage.FortifiedPush, Snowplow: true),
            };
        }

        var trample = false;
        var momentumPenalty = false;
        if (size >= anchorSize && !incapacitated && !IsMobBuckled(mob))
        {
            if (weight != VehicleWeightClass.Heavy)
            {
                if (weight == VehicleWeightClass.Weak)
                    return new MobBump(MobBumpKind.Block, Message: MobBumpMessage.Halt);

                var travelDir = travel == Vector2i.Zero
                    ? Direction.Invalid
                    : new Vector2(travel.X, travel.Y).GetDir();
                var facing = GetGridFacing(vehicle, mob);

                // facing vehicle stops it, facing away trampled
                if (travelDir != Direction.Invalid && facing == travelDir.GetOpposite())
                    return new MobBump(MobBumpKind.Block, Message: MobBumpMessage.Halt);

                if (travelDir != Direction.Invalid && facing == travelDir)
                    trample = true;
                else if (HasComp<XenoVehicleSideAnchorComponent>(mob))
                    return new MobBump(MobBumpKind.Block, Message: MobBumpMessage.Halt);
                else
                    momentumPenalty = true;
            }
        }
        else
        {
            switch (weight)
            {
                case VehicleWeightClass.Weak:
                    if (TryComp(vehicle, out VehicleRamComponent? ram) && size >= ram.DamageTakenMinimumSize)
                        return new MobBump(MobBumpKind.Block, RamsVehicle: true);

                    momentumPenalty = true;
                    break;
                case VehicleWeightClass.Light:
                    trample = true;
                    momentumPenalty = true;
                    break;
                default:
                    trample = true;
                    break;
            }
        }

        if (incapacitated)
            return new MobBump(MobBumpKind.PassThrough, Message: MobBumpMessage.Ram, Trample: trample, Snowplow: true);

        return new MobBump(MobBumpKind.Push, MobBumpPush.Aside, MobBumpMessage.Ram, trample, momentumPenalty, Snowplow: true);
    }

    private bool IsBumpedBy(EntityUid mob, EntityUid vehicle)
    {
        return TryComp(mob, out VehicleBumpedComponent? bumped) &&
               bumped.Vehicle == vehicle &&
               _timing.CurTime < bumped.Until;
    }

    private bool IsBumpedOutOfWay(EntityUid mob, EntityUid vehicle)
    {
        return IsBumpedBy(mob, vehicle) &&
               TryComp(mob, out VehicleBumpedComponent? bumped) &&
               !bumped.BlocksVehicle;
    }

    private static bool IsLeavingMob(Box2 vehicleAabb, Box2 mobAabb, Vector2 vehicleMove)
    {
        // vehicleAabb is where the vehicle wants to be, undo the move to get where it is now
        var currentAabb = vehicleAabb.Translated(-vehicleMove);
        var current = currentAabb.Intersect(mobAabb);
        if (current.Width <= 0f || current.Height <= 0f)
            return false;

        var offset = mobAabb.Center - currentAabb.Center;
        // moving away from the mobs center
        if (offset.X * vehicleMove.X <= 0f && offset.Y * vehicleMove.Y <= 0f)
            return true;

        // compare each axis, area barely changes on a thin side overlap
        var next = vehicleAabb.Intersect(mobAabb);
        return next.Width <= current.Width + LeavingDepthTolerance &&
               next.Height <= current.Height + LeavingDepthTolerance;
    }

    private bool IsLateralVehicleMove(EntityUid grid, Vector2i travel, Vector2 vehicleMove)
    {
        var direction = _transform.GetWorldRotation(grid).RotateVec(new Vector2(travel.X, travel.Y));
        var lateral = vehicleMove - direction * Vector2.Dot(vehicleMove, direction);
        return lateral.LengthSquared() > MinMoveDistance * MinMoveDistance;
    }

    private bool IsMobIncapacitated(EntityUid mob)
    {
        return _mobState.IsIncapacitated(mob) ||
               HasComp<StunnedComponent>(mob) ||
               _size.IsKnockedOut(mob);
    }

    private bool IsMobBuckled(EntityUid mob)
    {
        return TryComp(mob, out BuckleComponent? buckle) && buckle.Buckled;
    }

    private Direction GetGridFacing(EntityUid vehicle, EntityUid mob)
    {
        var rotation = _transform.GetWorldRotation(mob);
        if (Transform(vehicle).GridUid is { } grid)
            rotation -= _transform.GetWorldRotation(grid);

        return rotation.GetCardinalDir();
    }

    private static Vector2i GetVehicleTravelDirection(GridVehicleMoverComponent mover)
    {
        if (mover.IsPushMove)
            return mover.PushDirection;

        return mover.CurrentSpeed < 0f ? -mover.CurrentDirection : mover.CurrentDirection;
    }

    private bool IsMobBumpTurn(GridVehicleMoverComponent mover, Angle? overrideRotation)
    {
        if (overrideRotation is not { } rotation)
            return false;

        return mover.CurrentDirection == Vector2i.Zero ||
               !rotation.EqualsApprox(DirectionToVehicleRotation(mover.CurrentDirection));
    }

    private bool TryPushFortifiedMob(
        EntityUid vehicle,
        EntityUid mob,
        Vector2i travel,
        Box2 vehicleAabb,
        Box2 mobAabb)
    {
        if (Transform(vehicle).GridUid is not { } grid || !gridQ.TryComp(grid, out var gridComp))
            return false;

        var forward = _transform.GetWorldRotation(grid).RotateVec(new Vector2(travel.X, travel.Y));

        if (MathF.Abs(forward.X) < MinMoveDistance)
            forward.X = 0f;

        if (MathF.Abs(forward.Y) < MinMoveDistance)
            forward.Y = 0f;

        // exactly how far the vehicle would overlap the mob
        var distance = GetBoxExtent(vehicleAabb, forward) +
                       GetBoxExtent(mobAabb, forward) -
                       Vector2.Dot(mobAabb.Center - vehicleAabb.Center, forward);

        // more than a tile means we were already deep inside, dont teleport the mob
        if (distance <= 0f || distance > gridComp.TileSize)
            return false;

        if (!TryGetSidePushTarget(vehicle, mob, mobAabb, vehicleAabb, forward * distance, out var target, FortifiedPushWallSkin))
            return false;

        MoveFortifiedMob(vehicle, mob, target);
        return true;
    }

    private void MoveFortifiedMob(EntityUid vehicle, EntityUid mob, EntityCoordinates target)
    {
        var refresh = !IsBumpedBy(mob, vehicle);
        var xform = Transform(mob);
        var bumped = EnsureComp<VehicleBumpedComponent>(mob);
        bumped.Vehicle = vehicle;
        bumped.Until = _timing.CurTime + FortifiedPushTime;
        bumped.Reanchor |= xform.Anchored;
        bumped.PassedOver = false;
        bumped.BlocksVehicle = true;
        Dirty(mob, bumped);

        if (xform.Anchored)
        {
            // anchored mobs can only sit at tile centers, reanchored in UpdateBumpedMobs
            _transform.Unanchor(mob, xform);
            _physics.TrySetBodyType(mob, BodyType.KinematicController);
            refresh = true;
        }

        if (physicsQ.TryComp(mob, out var body))
        {
            _physics.SetLinearVelocity(mob, Vector2.Zero, body: body);
            _physics.SetAngularVelocity(mob, 0f, body: body);
        }

        _transform.SetCoordinates(mob, xform, target);

        if (refresh)
        {
            RefreshContacts(mob);

            if (!_net.IsClient)
                _rmcPulling.TryStopPullsOn(mob);
        }
    }

    private bool TryPushBumpedMob(
        EntityUid vehicle,
        GridVehicleMoverComponent mover,
        EntityUid mob,
        Vector2i travel,
        Box2 vehicleAabb,
        Box2 targetAabb,
        Vector2 snowplow)
    {
        if (!TryGetMobBumpPush(vehicle, mover, mob, travel, vehicleAabb, targetAabb, out var push, out var throwSpeed))
            return false;

        ThrowBumpedMob(vehicle, mover, mob, push + snowplow, true, throwSpeed);
        return true;
    }

    private bool TryGetMobBumpPush(
        EntityUid vehicle,
        GridVehicleMoverComponent mover,
        EntityUid mob,
        Vector2i travel,
        Box2 vehicleAabb,
        Box2 targetAabb,
        out Vector2 pushVector,
        out float throwSpeed)
    {
        pushVector = Vector2.Zero;
        var lateralSpeed = GetBumpThrowSpeed(mover);
        throwSpeed = lateralSpeed;
        if (Transform(mob).Anchored)
            return false;

        if (Transform(vehicle).GridUid is not { } grid || !gridQ.TryComp(grid, out var gridComp))
            return false;

        var mobAabb = GetCenteredMobAabb(mob, targetAabb);
        var forward = _transform.GetWorldRotation(grid).RotateVec(new Vector2(travel.X, travel.Y));

        // push to whichever side the mob is already on
        var lateral = new Vector2(-forward.Y, forward.X);
        var offset = Vector2.Dot(mobAabb.Center - vehicleAabb.Center, lateral);
        var side = MathF.Abs(offset) > BumpSideTieEpsilon ? MathF.Sign(offset) : GetMobBumpSide(vehicle, mob);

        // nearest side, then the other one, then straight ahead
        return TryPushMobAside(vehicle, mover, mob, mobAabb, vehicleAabb, forward, lateral * side, lateralSpeed, out pushVector, out throwSpeed) ||
               TryPushMobAside(vehicle, mover, mob, mobAabb, vehicleAabb, forward, -lateral * side, lateralSpeed, out pushVector, out throwSpeed) ||
               TryStepMob(vehicle, mob, mobAabb, vehicleAabb, forward * gridComp.TileSize, out pushVector);
    }

    private bool TryPushMobAside(
        EntityUid vehicle,
        GridVehicleMoverComponent mover,
        EntityUid mob,
        Box2 mobAabb,
        Box2 vehicleAabb,
        Vector2 forward,
        Vector2 side,
        float lateralSpeed,
        out Vector2 push,
        out float throwSpeed)
    {
        push = Vector2.Zero;
        throwSpeed = lateralSpeed;

        var offset = Vector2.Dot(mobAabb.Center - vehicleAabb.Center, side);
        var distance = GetBoxExtent(vehicleAabb, side) + GetBoxExtent(mobAabb, side) - offset + BumpSideMargin;
        if (distance <= MinMoveDistance)
            return false;

        var aside = side * distance;
        var flightTime = distance / lateralSpeed;
        // also carry the mob forward so the vehicle doesnt catch up before its clear
        var carry = forward * (MathF.Abs(mover.CurrentSpeed) * flightTime * BumpCarryFactor);

        if (!TryGetSidePushTarget(vehicle, mob, mobAabb, vehicleAabb, aside + carry, out var target) &&
            !TryGetSidePushTarget(vehicle, mob, mobAabb, vehicleAabb, aside, out target))
        {
            return false;
        }

        push = _transform.ToMapCoordinates(target).Position - _transform.GetWorldPosition(mob);
        throwSpeed = MathF.Max(lateralSpeed, push.Length() / flightTime);
        return push.LengthSquared() > MinMoveDistance * MinMoveDistance;
    }

    private static float GetBoxExtent(Box2 box, Vector2 axis)
    {
        return MathF.Abs(axis.X) * box.Width / 2f + MathF.Abs(axis.Y) * box.Height / 2f;
    }

    private bool TryStepMob(EntityUid vehicle, EntityUid mob, Box2 mobAabb, Box2 vehicleAabb, Vector2 step, out Vector2 push)
    {
        push = step;
        return TryGetSidePushTarget(vehicle, mob, mobAabb, vehicleAabb, push, out _);
    }

    private static float GetBumpThrowSpeed(GridVehicleMoverComponent mover)
    {
        return MathF.Max(MinBumpThrowSpeed, MathF.Abs(mover.CurrentSpeed) * BumpThrowSpeedFactor + BumpThrowSpeedBase);
    }

    private static void ApplyBumpSlowdown(GridVehicleMoverComponent mover, float frameTime)
    {
        if (mover.PendingBumpSlowdown >= 1f)
            return;

        if (MathF.Abs(mover.CurrentSpeed) <= MinVehicleSpeed)
        {
            mover.PendingBumpSlowdown = 1f;
            return;
        }

        // spread slowdown over few ticks
        var remaining = MathF.Pow(mover.PendingBumpSlowdown, MathF.Max(0f, 1f - frameTime / BumpSlowdownEaseTime));
        if (remaining > 0.99f)
            remaining = 1f;

        mover.CurrentSpeed *= mover.PendingBumpSlowdown / remaining;
        mover.PendingBumpSlowdown = remaining;
    }

    private bool TryGetMobPushOut(EntityUid vehicle, EntityUid mob, Box2 vehicleAabb, Box2 targetAabb, Vector2 vehicleMove, out Vector2 push)
    {
        push = Vector2.Zero;
        if (Transform(mob).Anchored && !_fortify.IsFortified(mob))
            return false;

        var centered = GetCenteredMobAabb(mob, targetAabb);
        if (!TryGetMobPush(vehicle, mob, vehicleAabb, centered, vehicleMove, out var target))
            return false;

        push = _transform.ToMapCoordinates(target).Position - _transform.GetWorldPosition(mob);
        return push.LengthSquared() > MinMoveDistance * MinMoveDistance;
    }

    private int GetMobBumpSide(EntityUid vehicle, EntityUid mob)
    {
        // seeded from the tick so the client predicts the same side
        unchecked
        {
            var seed = 17;
            seed = seed * 31 + GetNetEntity(vehicle).Id;
            seed = seed * 31 + GetNetEntity(mob).Id;
            seed = seed * 31 + (int) _timing.CurTick.Value;
            seed ^= seed >> 16;
            seed *= 0x45d9f3b;
            seed ^= seed >> 16;
            return (seed & 1) == 0 ? 1 : -1;
        }
    }

    private void ThrowBumpedMob(
        EntityUid vehicle,
        GridVehicleMoverComponent mover,
        EntityUid mob,
        Vector2 push,
        bool markBumped,
        float? throwSpeed = null)
    {
        var distance = push.Length();
        if (distance <= MinMoveDistance)
            return;

        var speed = throwSpeed ?? GetBumpThrowSpeed(mover);
        var friction = GetBumpFriction(mob);
        var xform = Transform(mob);
        var reanchor = xform.Anchored && _fortify.IsFortified(mob);

        if (markBumped || reanchor)
        {
            var bumped = EnsureComp<VehicleBumpedComponent>(mob);
            bumped.Vehicle = markBumped ? vehicle : null;
            bumped.Until = _timing.CurTime + GetBumpDuration(distance, speed, friction);
            bumped.Reanchor |= reanchor;
            bumped.PassedOver = false;
            bumped.BlocksVehicle = false;
            Dirty(mob, bumped);
        }

        // the throw itself is not predicted, the marker already lets the vehicle through
        if (_net.IsClient)
        {
            RefreshContacts(mob);
            return;
        }

        if (reanchor)
        {
            _transform.Unanchor(mob, xform);
            _physics.TrySetBodyType(mob, BodyType.KinematicController);
        }

        if (physicsQ.TryComp(mob, out var body))
        {
            _physics.SetLinearVelocity(mob, Vector2.Zero, body: body);
            _physics.SetAngularVelocity(mob, 0f, body: body);
        }

        RefreshContacts(mob);
        _rmcPulling.TryStopPullsOn(mob);
        _throwing.TryThrow(
            mob,
            push,
            speed,
            friction: friction,
            compensateFriction: true,
            animated: false,
            playSound: false,
            doSpin: false,
            rotate: false);
    }

    private void PassOverMob(EntityUid vehicle, EntityUid mob)
    {
        var bumped = EnsureComp<VehicleBumpedComponent>(mob);
        bumped.Vehicle = vehicle;
        bumped.Until = _timing.CurTime + PassOverTime;
        bumped.PassedOver = true;
        bumped.BlocksVehicle = false;
        Dirty(mob, bumped);
        RefreshContacts(mob);
    }

    private void OnBumpedState(Entity<VehicleBumpedComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        RefreshContacts(ent);
    }

    private void RefreshContacts(EntityUid uid)
    {
        // PreventCollideEvent is only raised when a contact is created
        if (physicsQ.TryComp(uid, out var body) && body.CanCollide && body.BodyType != BodyType.Static)
            _broadphase.RegenerateContacts((uid, body));
    }

    private float GetBumpFriction(EntityUid mob)
    {
        var friction = _tileFriction;
        if (TryComp(mob, out InputMoverComponent? input) &&
            input.CanMove &&
            TryComp(mob, out MovementSpeedModifierComponent? modifier))
        {
            friction = modifier.FrictionNoInput;
        }

        return MathF.Max(friction, MinBumpFriction);
    }

    private static TimeSpan GetBumpDuration(float distance, float speed, float friction)
    {
        // flight time plus the time it takes to slide to a stop
        var flight = distance / speed * ThrowingSystem.FlyTimePercentage;
        return TimeSpan.FromSeconds(flight + BumpSettleTimeConstants / friction) + BumpedGrace;
    }

    private bool IsVehicleOver(EntityUid? vehicle, EntityUid mob)
    {
        return vehicle is { } uid &&
               !TerminatingOrDeleted(uid) &&
               Transform(uid).MapID == Transform(mob).MapID &&
               _physics.GetWorldAABB(uid).Intersects(_physics.GetWorldAABB(mob));
    }

    private bool WouldReanchorUnderVehicle(EntityUid? vehicle, EntityUid mob, TransformComponent xform)
    {
        if (vehicle is not { } uid || TerminatingOrDeleted(uid) || Transform(uid).MapID != xform.MapID)
            return false;

        if (xform.GridUid is not { } grid || !gridQ.TryComp(grid, out var gridComp))
            return false;

        var tile = _map.TileIndicesFor(grid, gridComp, xform.Coordinates);
        var center = _transform.ToMapCoordinates(_map.GridTileToLocal(grid, gridComp, tile)).Position;
        var anchored = Box2.CenteredAround(center, _physics.GetWorldAABB(mob).Size).Enlarged(-ReanchorOverlapSkin);
        return anchored.Intersects(_physics.GetWorldAABB(uid));
    }

    private void UpdateBumpedMobs()
    {
        if (_net.IsClient)
            return;

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VehicleBumpedComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var bumped, out var xform))
        {
            // keep ignoring mob for as long as its still under the vehicle
            if (bumped.PassedOver && IsVehicleOver(bumped.Vehicle, uid))
            {
                if (bumped.Until - now < PassOverTime / 2)
                {
                    bumped.Until = now + PassOverTime;
                    Dirty(uid, bumped);
                }

                continue;
            }

            if (now < bumped.Until)
                continue;

            if (bumped.Reanchor &&
                !xform.Anchored &&
                TryComp(uid, out XenoFortifyComponent? fortify) &&
                fortify.Fortified &&
                !fortify.CanMoveFortified)
            {
                // wait until the vehicle moves off the tile
                if (WouldReanchorUnderVehicle(bumped.Vehicle, uid, xform))
                    continue;

                if (physicsQ.TryComp(uid, out var body))
                    _physics.SetLinearVelocity(uid, Vector2.Zero, body: body);

                _transform.AnchorEntity((uid, xform));
            }

            if (now < bumped.NextSlowdown)
            {
                if (bumped.Reanchor)
                {
                    bumped.Reanchor = false;
                    Dirty(uid, bumped);
                }

                continue;
            }

            RemCompDeferred<VehicleBumpedComponent>(uid);
        }

        _staleMobBumps.Clear();
        foreach (var (bump, last) in _lastMobBump)
        {
            if (now - last > BumpHistoryLifetime)
                _staleMobBumps.Add(bump);
        }

        foreach (var bump in _staleMobBumps)
        {
            _lastMobBump.Remove(bump);
        }
    }

    private bool TryStartMobBumpCooldown(EntityUid vehicle, EntityUid mob)
    {
        var cooldown = CompOrNull<VehicleRamComponent>(vehicle)?.BlockedCooldown ?? TimeSpan.Zero;
        var now = _timing.CurTime;
        if (_lastMobBump.TryGetValue((vehicle, mob), out var last) && now < last + cooldown)
            return false;

        _lastMobBump[(vehicle, mob)] = now;
        return true;
    }

    private bool TryStartBumpSlowdown(EntityUid vehicle, EntityUid mob)
    {
        if (!TryComp(mob, out VehicleBumpedComponent? bumped))
            return true;

        var now = _timing.CurTime;
        if (now < bumped.NextSlowdown)
            return false;

        bumped.NextSlowdown = now + (CompOrNull<VehicleRamComponent>(vehicle)?.BlockedCooldown ?? TimeSpan.Zero);
        Dirty(mob, bumped);
        return true;
    }

    private void ApplyMobBumpEffects(
        EntityUid vehicle,
        EntityUid mob,
        MobBump bump,
        RamHardpoints hardpoints,
        ref bool playedCollisionSound)
    {
        if (_net.IsClient)
            return;

        if (bump.RamsVehicle && TryComp(vehicle, out VehicleRamComponent? ram))
        {
            _damageable.TryChangeDamage(vehicle, ram.DamageTaken);
            PlayCollisionSound(vehicle, ref playedCollisionSound);
        }

        PopupMobBump(vehicle, mob, bump.Message);

        if (bump.Snowplow && hardpoints.Snowplow is { } snowplow)
            ApplySnowplowDamage(vehicle, mob, snowplow);

        if (bump.Trample)
            ApplyXenoTrample(vehicle, mob, hardpoints.TrampleBonus);
    }

    private void PopupMobBump(EntityUid vehicle, EntityUid mob, MobBumpMessage message)
    {
        var (others, self) = message switch
        {
            MobBumpMessage.Halt => ("rmc-vehicle-xeno-halt-others", "rmc-vehicle-xeno-halt-self"),
            MobBumpMessage.Slow => ("rmc-vehicle-xeno-slow-others", "rmc-vehicle-xeno-slow-self"),
            MobBumpMessage.FortifiedPush => ("rmc-vehicle-xeno-fortified-push-others", "rmc-vehicle-xeno-fortified-push-self"),
            MobBumpMessage.Ram => ("rmc-vehicle-mob-ram-others", "rmc-vehicle-mob-ram-self"),
            _ => (null, null),
        };

        if (others == null || self == null)
            return;

        _popup.PopupEntity(Loc.GetString(others, ("mob", mob), ("vehicle", vehicle)), mob, Filter.PvsExcept(mob), true, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString(self, ("vehicle", vehicle)), mob, mob, PopupType.MediumCaution);
    }

    private RamHardpoints GetRamHardpoints(EntityUid vehicle)
    {
        Entity<VehicleSnowplowAttachmentComponent>? snowplow = null;
        var trampleBonus = 0f;

        _installedHardpoints.Clear();
        _hardpoints.GetInstalledHardpoints(vehicle, _installedHardpoints);
        foreach (var hardpoint in _installedHardpoints)
        {
            if (TryComp(hardpoint, out VehicleSnowplowAttachmentComponent? plow) &&
                _hardpoints.IsFunctionalHardpoint(hardpoint) &&
                (snowplow is not { } current || plow.ThrowDistance > current.Comp.ThrowDistance))
            {
                snowplow = (hardpoint, plow);
            }

            if (TryComp(hardpoint, out VehicleTrampleAttachmentComponent? trample))
                trampleBonus = MathF.Max(trampleBonus, trample.PercentBonus);
        }

        return new RamHardpoints(snowplow, trampleBonus);
    }

    private Vector2 GetSnowplowThrow(EntityUid vehicle, GridVehicleMoverComponent mover, RamHardpoints hardpoints)
    {
        if (hardpoints.Snowplow is not { } snowplow ||
            snowplow.Comp.ThrowDistance <= 0f ||
            mover.CurrentDirection == Vector2i.Zero ||
            Transform(vehicle).GridUid is not { } grid)
        {
            return Vector2.Zero;
        }

        var facing = new Vector2(mover.CurrentDirection.X, mover.CurrentDirection.Y);
        return _transform.GetWorldRotation(grid).RotateVec(facing) * snowplow.Comp.ThrowDistance;
    }

    private void ApplySnowplowDamage(EntityUid vehicle, EntityUid mob, Entity<VehicleSnowplowAttachmentComponent> snowplow)
    {
        var amount = _random.Next(snowplow.Comp.MinDamage, snowplow.Comp.MaxDamage + 1);
        var damage = new DamageSpecifier { DamageDict = { [snowplow.Comp.DamageType] = FixedPoint2.New(amount) } };
        _damageable.TryChangeDamage(mob, damage, true, origin: GetVehicleDriver(vehicle), tool: vehicle);
    }

    private void ApplyXenoTrample(EntityUid vehicle, EntityUid mob, float trampleBonus)
    {
        if (!TryComp(vehicle, out VehicleRamComponent? ram) ||
            !_mobThresholds.TryGetIncapThreshold(mob, out var maxHealth))
        {
            return;
        }

        var tier = CompOrNull<XenoComponent>(mob)?.Tier ?? 0;
        var percent = ram.TrampleTierPercent.GetValueOrDefault(tier, ram.TrampleOtherTierPercent) * ram.TrampleMultiplier;

        if (ram.TrampleArmorDivisor > 0f && TryComp(mob, out CMArmorComponent? armor))
            percent -= MathF.Floor(armor.XenoArmor / ram.TrampleArmorDivisor);

        percent += trampleBonus;
        percent = MathF.Max(percent, ram.TrampleMinPercent);

        var amount = MathF.Floor(maxHealth.Value.Float() / 100f * percent);
        if (amount <= 0f)
            return;

        var damage = new DamageSpecifier { DamageDict = { [ram.TrampleDamageType] = FixedPoint2.New(amount) } };
        _damageable.TryChangeDamage(mob, damage, true, origin: GetVehicleDriver(vehicle), tool: vehicle);
    }

    private EntityUid? GetVehicleDriver(EntityUid vehicle)
    {
        return CompOrNull<VehicleComponent>(vehicle)?.Operator;
    }
}
