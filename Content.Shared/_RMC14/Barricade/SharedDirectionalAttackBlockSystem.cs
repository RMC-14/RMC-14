using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Projectiles;
using Content.Shared._RMC14.Random;
using Content.Shared._RMC14.Weapons.Melee;
using Content.Shared.Atmos;
using Content.Shared.Damage;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Barricade;

public abstract partial class SharedDirectionalAttackBlockSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private RMCProjectileSystem _rmcProjectile = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<MobStateComponent, MeleeAttackAttemptEvent>(OnMeleeAttackAttempt);
        SubscribeLocalEvent<ProjectileCoverComponent, PreventCollideEvent>(OnBarricadePreventCollide);
    }

    private void OnMeleeAttackAttempt(Entity<MobStateComponent> ent, ref MeleeAttackAttemptEvent args)
    {
        foreach (var potentialTarget in args.PotentialTargets)
        {
            if(potentialTarget == args.Target)
                break;

            var target = GetEntity(potentialTarget);

            if (!IsAttackBlocked(ent, target))
                continue;

            var newCoordinates = GetNetCoordinates(_transform.GetMoverCoordinates(GetEntity(potentialTarget)));

            // The attack has been blocked, swap the attack target to the blocking entity.
            switch (args.Attack)
            {
                case LightAttackEvent light:
                    args.Attack = new LightAttackEvent(potentialTarget, args.Weapon, newCoordinates);
                    break;
                // A disarm attempt is turned into a light attack on the blocking entity.
                case DisarmAttackEvent disarm:
                    args.Attack = new LightAttackEvent(potentialTarget, args.Weapon, newCoordinates);
                    break;
            }
            break;
        }
    }

    private void OnBarricadePreventCollide(Entity<ProjectileCoverComponent> ent, ref PreventCollideEvent args)
    {
        if (args.Cancelled)
            return;

        if (!TryComp(args.OtherEntity, out ProjectileComponent? projectile))
            return;

        var barricadeNet = GetNetEntity(ent.Owner);

        if (TryComp(args.OtherEntity, out ProjectileCoverPassedComponent? passed) && passed.Barricades.Contains(barricadeNet))
        {
            args.Cancelled = true;
            return;
        }

        var isTarget = TryComp(args.OtherEntity, out TargetedProjectileComponent? targeted) && targeted.Target == ent.Owner;

        TryComp(args.OtherEntity, out ProjectileCoverInteractionComponent? interaction);
        if (!isTarget && interaction is { IgnoreCover: true })
        {
            args.Cancelled = true;
            MarkPassed(args.OtherEntity, barricadeNet);
            return;
        }

        if (!TryComp(args.OtherEntity, out RMCProjectileAccuracyComponent? accuracy) || accuracy.ShotFrom is not { } shotFrom)
            return;

        var accuracyValue = (float) _rmcProjectile.GetEffectiveAccuracy((args.OtherEntity, accuracy), GetTileDistance(ent.Owner, shotFrom));

        var tick = _timing.CurTick.Value;
        var barricadeId = (long) barricadeNet.Id;
        var random = new Xoshiro128P(accuracy.GunSeed, ((long) tick << 32) | barricadeId);

        if (isTarget && random.NextFloat(0, 100) < accuracyValue)
            return;

        var velocity = _transform.GetWorldRotation(Transform(args.OtherEntity).ParentUid).RotateVec(args.OtherBody.LinearVelocity);
        var hitChance = GetCoverHitChance(ent, velocity, shotFrom, accuracy, interaction is { StoppedByCover: true });

        if (random.NextFloat(0, 100) >= hitChance)
        {
            args.Cancelled = true;
            MarkPassed(args.OtherEntity, barricadeNet);
        }
    }

    /// <summary>
    ///     Get the chance, out of 100, that a projectile hits cover it was not aimed at.
    /// </summary>
    public float GetCoverHitChance(
        Entity<ProjectileCoverComponent> cover,
        Vector2 velocity,
        EntityCoordinates shotFrom,
        RMCProjectileAccuracyComponent accuracy,
        bool stoppedByCover)
    {
        var facingVec = _transform.GetWorldRotation(cover.Owner).GetDir().ToVec();
        var alongFacing = Vector2.Dot(velocity, facingVec);
        if (MathF.Abs(alongFacing) <= 0.001f * velocity.Length())
            return 0;

        var facing = alongFacing < 0;
        if (facing && stoppedByCover)
            return 100;

        var tiles = GetTileDistance(cover.Owner, shotFrom);
        var distance = facing ? tiles - 1 : tiles;
        if (distance < 1 || !facing && distance > 3)
            return 0;

        var accuracyValue = (float) _rmcProjectile.GetEffectiveAccuracy((EntityUid.Invalid, accuracy), tiles);
        var coverage = (float) cover.Comp.Coverage;
        return Math.Min(coverage, coverage * distance / 6f + 50f * (1f - accuracyValue / 100f));
    }

    private int GetTileDistance(EntityUid barricade, EntityCoordinates shotFrom)
    {
        var xform = Transform(barricade);
        if (xform.GridUid is { } gridUid &&
            TryComp(gridUid, out MapGridComponent? grid) &&
            _transform.GetMapId(shotFrom) == xform.MapID)
        {
            var barricadeTile = _map.TileIndicesFor(gridUid, grid, xform.Coordinates);
            var shotFromTile = _map.TileIndicesFor(gridUid, grid, shotFrom);
            var diff = barricadeTile - shotFromTile;
            return Math.Max(Math.Abs(diff.X), Math.Abs(diff.Y));
        }

        var barricadePos = _transform.GetMapCoordinates(barricade).Position;
        var shotFromPos = _transform.ToMapCoordinates(shotFrom).Position;
        return (int) MathF.Round((barricadePos - shotFromPos).Length());
    }

    private void MarkPassed(EntityUid projectile, NetEntity barricadeNet)
    {
        var passed = EnsureComp<ProjectileCoverPassedComponent>(projectile);
        passed.Barricades.Add(barricadeNet);
    }

    /// <summary>
    ///     Check if the attack is blocked by the target.
    /// </summary>
    /// <param name="attacker">The entity doing the attack</param>
    /// <param name="target">The target of the attack</param>
    /// <returns>True if the attack is blocked</returns>
    public bool IsAttackBlocked(EntityUid attacker, EntityUid target)
    {
        if (!TryComp(target, out DirectionalAttackBlockerComponent? blocker) || !Transform(target).Anchored)
            return false;

        if (!blocker.BlockMarineAttacks && HasComp<MarineComponent>(attacker))
            return false;

        if (!IsFacingTarget(target, attacker))
            return false;

        var tick = _timing.CurTick.Value;
        var iD = GetNetEntity(attacker).Id;
        var seed = ((long)tick << 32) | (uint)iD;

        if (TryComp(target, out DamageableComponent? damageable))
        {
            var blockChance = Math.Max(blocker.MinimumBlockChance, (blocker.MaxHealth - (float) damageable.TotalDamage) / blocker.MaxHealth);
            var blockRoll = new Xoroshiro64S(seed).NextFloat(0, 1);

            if (blockChance < blockRoll)
                return false;
        }
        return true;
    }

    private sbyte GetRelativeDiff(EntityUid blocker, EntityUid target, EntityCoordinates? originCoordinates = null)
    {
        var targetCoordinates = originCoordinates ?? _transform.GetMoverCoordinates(target);

        var blockerCoordinates = _transform.GetMoverCoordinateRotation(blocker, Transform(blocker));
        var diff = targetCoordinates.Position - blockerCoordinates.Coords.Position;
        var dir = diff.Normalized().GetDir();
        var blockerDirection = blockerCoordinates.worldRot.GetDir();
        var relativeDiff = Math.Abs(dir - blockerDirection);

        return relativeDiff;
    }

    /// <summary>
    ///     Check if the blocker is facing towards the target.
    /// </summary>
    /// <param name="blocker">The entity whose direction is checked.</param>
    /// <param name="target">The entity that is checked to see if it is in front of the blocker</param>
    /// <param name="originCoordinates">The target coordinates to check, if left empty the targets current coordinates will be used</param>
    /// <returns>True if the blocker is facing the target</returns>
    public bool IsFacingTarget(EntityUid blocker, EntityUid target, EntityCoordinates? originCoordinates = null)
    {
        var relativeDiff = GetRelativeDiff(blocker, target, originCoordinates);

        // Only block if the leap originates from a location that is at most one ordinal direction away from the direction the blocker is facing (135 degree cone).
        // For example, if the blocker is facing North, the leap will be blocked if it originates from a position to the North-West, North, or North-East of the blocker.
        return relativeDiff is 0 or 1 or 7; // Front
    }

    /// <summary>
    ///     Check if the blocker is behind the target.
    /// </summary>
    /// <param name="blocker">The entity whose direction is checked.</param>
    /// <param name="target">The entity that is checked to see if it is behind the blocker</param>
    /// <param name="originCoordinates">The target coordinates to check, if left empty the targets current coordinates will be used</param>
    /// <returns>True if the blocker is behind the target</returns>
    public bool IsBehindTarget(EntityUid blocker, EntityUid target, EntityCoordinates? originCoordinates = null)
    {
        var relativeDiff = GetRelativeDiff(blocker, target, originCoordinates);

        // Only block if the leap originates from a location that is at most one ordinal direction away from the direction the blocker is facing (135 degree cone).
        // For example, if the blocker is facing North, the leap will be blocked if it originates from a position to the South-West, South, or South-East of the blocker.
        return relativeDiff is 3 or 4 or 5; // Opposite directions
    }

    public bool IsDirectionBlocked(EntityUid origin, AtmosDirection cardinal, float checkRange = 0.6f, CollisionGroup collisionGroup = CollisionGroup.BarricadeImpassable | CollisionGroup.BulletImpassable)
    {
        var xform = Transform(origin);
        var coordinates = _transform.GetMapCoordinates(xform);
        var direction = (Vector2) cardinal.CardinalToIntVec();

        if (xform.GridUid is { } grid)
            direction = _transform.GetWorldRotation(grid).RotateVec(direction);

        return IsDirectionBlocked(coordinates.MapId, coordinates.Position, direction, checkRange, collisionGroup);
    }

    public bool IsDirectionBlocked(EntityUid origin, Vector2 direction, float checkRange = 0.6f, CollisionGroup collisionGroup = CollisionGroup.BarricadeImpassable | CollisionGroup.BulletImpassable)
    {
        if (direction == Vector2.Zero)
            return false;

        var originPosition = _transform.GetMoverCoordinates(origin).Position;
        return IsDirectionBlocked(Transform(origin).MapID, originPosition, direction, checkRange, collisionGroup);
    }

    private bool IsDirectionBlocked(MapId mapId, Vector2 originPosition, Vector2 direction, float checkRange, CollisionGroup collisionGroup)
    {
        var ray = new CollisionRay(originPosition, direction, (int)collisionGroup);
        var intersect = _physics.IntersectRayWithPredicate(mapId, ray, checkRange, e => !Transform(e).Anchored);
        return intersect.Any();
    }
}
