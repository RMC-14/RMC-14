using System.Numerics;
using Content.Shared._RMC14.Barricade;
using Content.Shared._RMC14.Fireman;
using Content.Shared._RMC14.Movement;
using Content.Shared._RMC14.Projectiles;
using Content.Shared._RMC14.Stealth;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Construction.Nest;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Projectile;
using Content.Shared._RMC14.Xenonids.Rest;
using Content.Shared.CCVar;
using Content.Shared.Damage.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Projectiles;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._RMC14.Xenonids.Targeting;

public sealed partial class XenoProjectilePreviewSystem : EntitySystem
{
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private SharedDirectionalAttackBlockSystem _directionalBlock = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedRMCLagCompensationSystem _rmcLag = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const float MaxRangeTolerance = 0.1f;
    private const float SpreadStep = 3f;
    private const float CoverBlockThreshold = 50f;

    private readonly HashSet<EntityUid> _hits = new();
    private readonly Dictionary<EntityUid, Box2> _inPath = new();
    private readonly List<SpreadObstacle> _obstacles = new();

    public bool TryGetFlight(
        EntityUid xeno,
        EntProtoId projectileId,
        MapCoordinates origin,
        Vector2 direction,
        float speed,
        out ProjectileFlight flight,
        float? stopDistance = null,
        float? maxRange = null,
        EntityUid? target = null,
        Func<EntityUid, bool>? pierces = null,
        HashSet<EntityUid>? pierced = null)
    {
        flight = default;
        if (!TryGetProjectile(projectileId, out var projectile))
            return false;

        if (maxRange != null)
            projectile = projectile with { MaxRange = maxRange.Value };

        var shotFrom = _transform.ToCoordinates(origin);
        var angle = direction.ToWorldAngle() + projectile.Angle;
        EntityUid? blocker = null;
        FindInPath(xeno, projectile, target, origin, shotFrom, direction, Fly(xeno, projectile, speed, stopDistance, null).Last);

        // projectiles only hit what they overlap at the start of a physics substep
        var (distance, last) = Fly(xeno, projectile, speed, stopDistance, step =>
        {
            var transform = new Transform(origin.Position + direction * step, angle);
            if (!NearInPath(projectile.Shape.ComputeAABB(transform, 0)))
                return true;

            _hits.Clear();
            _lookup.GetEntitiesIntersecting(
                origin.MapId,
                projectile.Shape,
                transform,
                _hits,
                LookupFlags.Dynamic | LookupFlags.Static);

            _hits.RemoveWhere(uid => !_inPath.ContainsKey(uid));
            foreach (var hit in _hits)
            {
                if (pierces == null || !pierces(hit))
                    blocker = hit;
            }

            if (blocker != null)
                return false;

            pierced?.UnionWith(_hits);
            return true;
        });

        var length = last + GetHalfLength(projectile);
        if (blocker != null)
        {
            var ray = new CollisionRay(origin.Position, direction, projectile.Mask);
            foreach (var hit in _physics.IntersectRayWithPredicate(origin.MapId, ray, length, uid => uid != blocker))
            {
                length = hit.Distance;
            }
        }

        flight = new ProjectileFlight(projectile.Prototype, direction, distance, length, blocker);
        return true;
    }

    public void GetSpread(
        EntityUid xeno,
        EntProtoId projectileId,
        MapCoordinates origin,
        Vector2 direction,
        Angle spread,
        float speed,
        List<Vector2> points,
        float? maxRange = null)
    {
        points.Clear();
        if (!TryGetProjectile(projectileId, out var projectile))
            return;

        if (maxRange != null)
            projectile = projectile with { MaxRange = maxRange.Value };

        var shotFrom = _transform.ToCoordinates(origin);
        var reach = Fly(xeno, projectile, speed, null, null).Last + GetHalfLength(projectile);
        var steps = Math.Max(1, (int) Math.Ceiling(spread.Degrees / SpreadStep));
        var full = spread.Degrees >= 360;
        if (!full)
            points.Add(origin.Position);

        FindObstacles(origin, reach, projectile.Mask);
        for (var i = 0; i <= steps; i++)
        {
            var shot = new Angle(spread.Theta * ((double) i / steps - 0.5)).RotateVec(direction);
            var length = reach;
            foreach (var obstacle in _obstacles)
            {
                var ray = new Ray(obstacle.Origin, Vector2.TransformNormal(shot, obstacle.ToLocal));
                if (ray.Intersects(obstacle.Bounds, out var hit, out _) &&
                    hit < length &&
                    !Passes(xeno, projectile, null, obstacle.Uid, shotFrom, shot))
                {
                    length = hit;
                }
            }

            points.Add(origin.Position + shot * length);
        }

        if (!full)
            points.Add(origin.Position);
    }

    public float GetMinimumRange(EntProtoId projectileId)
    {
        return TryGetProjectile(projectileId, out var projectile) ? projectile.Accuracy?.MinimumRange ?? 0f : 0f;
    }

    private void FindInPath(
        EntityUid xeno,
        in ProjectileData projectile,
        EntityUid? target,
        MapCoordinates origin,
        EntityCoordinates shotFrom,
        Vector2 direction,
        float length)
    {
        _inPath.Clear();
        var shape = projectile.Shape.ComputeAABB(new Transform(Vector2.Zero, 0f), 0);
        var radius = Vector2.Max(Vector2.Abs(shape.BottomLeft), Vector2.Abs(shape.TopRight)).Length();
        var path = new Box2(-radius, -radius, length + radius, radius).Translated(origin.Position);
        var bounds = new Box2Rotated(path, direction.ToAngle(), origin.Position);
        foreach (var uid in _lookup.GetEntitiesIntersecting(origin.MapId, bounds, LookupFlags.Dynamic | LookupFlags.Static))
        {
            if (Collides(uid, projectile.Mask) && !Passes(xeno, projectile, target, uid, shotFrom, direction))
                _inPath.Add(uid, _physics.GetWorldAABB(uid));
        }
    }

    private bool NearInPath(Box2 bounds)
    {
        foreach (var other in _inPath.Values)
        {
            if (other.Intersects(bounds))
                return true;
        }

        return false;
    }

    private void FindObstacles(MapCoordinates origin, float range, int mask)
    {
        _obstacles.Clear();
        _hits.Clear();
        _lookup.GetEntitiesInRange(
            origin.MapId,
            origin.Position,
            range,
            _hits,
            LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Approximate);

        foreach (var uid in _hits)
        {
            var xform = Transform(uid);
            if (HasComp<MobStateComponent>(uid) ||
                !TryComp(uid, out FixturesComponent? fixtures) ||
                (xform.GridUid ?? xform.MapUid) is not { } parent)
            {
                continue;
            }

            var toLocal = _transform.GetInvWorldMatrix(parent);
            var position = Vector2.Transform(origin.Position, toLocal);
            foreach (var fixture in fixtures.Fixtures.Values)
            {
                if (!fixture.Hard || (fixture.CollisionLayer & mask) == 0)
                    continue;

                foreach (var proxy in fixture.Proxies)
                {
                    _obstacles.Add(new SpreadObstacle(uid, proxy.AABB, position, toLocal));
                }
            }
        }
    }

    private (float Distance, float Last) Fly(
        EntityUid xeno,
        in ProjectileData projectile,
        float speed,
        float? stopDistance,
        Func<float, bool>? step)
    {
        var substeps = _rmcLag.GetSubsteps();
        var frameTime = 1f / (_timing.TickRate * substeps);
        var friction = Transform(xeno).GridUid == null ? CCVars.OffgridFriction : CCVars.AirFriction;
        var damping = Math.Max(_config.GetCVar(CCVars.MinFriction), _config.GetCVar(friction));
        var stopTick = stopDistance == null
            ? int.MaxValue
            : (int) MathF.Ceiling(stopDistance.Value / speed * _timing.TickRate - 0.001f);

        var distance = 0f;
        var last = 0f;
        for (var i = 0; speed > 0f; i++)
        {
            // range & fly time are only checked between ticks
            if (i % substeps == 0 &&
                (distance >= projectile.MaxRange - MaxRangeTolerance || i / substeps >= stopTick))
            {
                break;
            }

            if (distance < projectile.MaxRange)
            {
                last = distance;
                if (step != null && !step(distance))
                    break;
            }

            speed *= Math.Clamp(1f - frameTime * damping, 0f, 1f);
            distance += speed * frameTime;
        }

        return (distance, last);
    }

    private bool TryGetProjectile(EntProtoId id, out ProjectileData data)
    {
        data = default;
        if (!_prototypes.TryIndex<EntityPrototype>(id, out var prototype) ||
            !prototype.TryComp<ProjectileComponent>(out var projectile, _componentFactory) ||
            !prototype.TryComp<ProjectileMaxRangeComponent>(out var maxRange, _componentFactory) ||
            !prototype.TryComp<FixturesComponent>(out var fixtures, _componentFactory) ||
            !fixtures.Fixtures.TryGetValue(SharedProjectileSystem.ProjectileFixture, out var fixture))
        {
            return false;
        }

        var mask = 0;
        foreach (var other in fixtures.Fixtures.Values)
        {
            mask |= other.CollisionMask;
        }

        prototype.TryComp<XenoProjectileComponent>(out var xenoProjectile, _componentFactory);
        prototype.TryComp<RMCProjectileAccuracyComponent>(out var accuracy, _componentFactory);
        prototype.TryComp<ProjectileCoverInteractionComponent>(out var cover, _componentFactory);
        data = new ProjectileData(
            prototype,
            fixture.Shape,
            mask,
            projectile.Angle,
            maxRange.Max,
            xenoProjectile is { DeleteOnFriendlyXeno: true } or { StopOnFriendlyXeno: true } or { CancelSameHiveCollide: false },
            prototype.HasComp<PreventCollideWithDeadComponent>(_componentFactory),
            prototype.HasComp<RMCIgnoreRequiredProjectileTargetComponent>(_componentFactory),
            accuracy,
            cover?.IgnoreCover ?? false,
            cover?.StoppedByCover ?? false);

        return true;
    }

    private static float GetHalfLength(in ProjectileData projectile)
    {
        return projectile.Shape.ComputeAABB(new Transform(Vector2.Zero, 0f), 0).Height / 2f;
    }

    public bool Collides(EntityUid uid, int mask)
    {
        if (!TryComp(uid, out FixturesComponent? fixtures))
            return false;

        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (fixture.Hard && (fixture.CollisionLayer & mask) != 0)
                return true;
        }

        return false;
    }

    private bool Passes(EntityUid xeno, in ProjectileData projectile, EntityUid? target, EntityUid other, EntityCoordinates shotFrom, Vector2 direction)
    {
        if (other == xeno ||
            HasComp<EntityActiveInvisibleComponent>(other) ||
            HasComp<XenoNestedComponent>(other) ||
            HasComp<BeingFiremanCarriedComponent>(other) ||
            projectile.PassesDead && _mobState.IsDead(other))
        {
            return true;
        }

        if (!projectile.HitsFriendlyXenos &&
            _hive.FromSameHive(xeno, other) &&
            (HasComp<XenoComponent>(other) || HasComp<HiveCoreComponent>(other)) &&
            !HasComp<XenoConstructComponent>(other))
        {
            return true;
        }

        if (other == target)
            return false;

        if (!projectile.HitsUntargeted && HasComp<XenoRestingComponent>(other))
            return true;

        if (TryComp(other, out RequireProjectileTargetComponent? require) &&
            require.Active &&
            (!projectile.HitsUntargeted || _mobState.IsDead(other)))
        {
            return true;
        }

        if (!TryComp(other, out ProjectileCoverComponent? cover))
            return false;

        if (projectile.IgnoresCover)
            return true;

        if (projectile.Accuracy == null)
            return false;

        // cover blocks by chance, so show the more likely outcome
        return _directionalBlock.GetCoverHitChance(
            (other, cover),
            direction,
            shotFrom,
            projectile.Accuracy,
            projectile.StoppedByCover) < CoverBlockThreshold;
    }

    private readonly record struct ProjectileData(
        EntityPrototype Prototype,
        IPhysShape Shape,
        int Mask,
        Angle Angle,
        float MaxRange,
        bool HitsFriendlyXenos,
        bool PassesDead,
        bool HitsUntargeted,
        RMCProjectileAccuracyComponent? Accuracy,
        bool IgnoresCover,
        bool StoppedByCover);

    private readonly record struct SpreadObstacle(EntityUid Uid, Box2 Bounds, Vector2 Origin, Matrix3x2 ToLocal);
}

public readonly record struct ProjectileFlight(
    EntityPrototype Projectile,
    Vector2 Direction,
    float Distance,
    float Length,
    EntityUid? Blocker);
