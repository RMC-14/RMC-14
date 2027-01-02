using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.Damage.ObstacleSlamming;
using Content.Shared._RMC14.Fireman;
using Content.Shared._RMC14.Movement;
using Content.Shared._RMC14.Stealth;
using Content.Shared._RMC14.Stun;
using Content.Shared._RMC14.Xenonids.Construction.Nest;
using Content.Shared.CCVar;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Physics;
using Content.Shared.Throwing;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Collision.Shapes;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Dynamics;

namespace Content.Client._RMC14.Xenonids.Targeting;

public sealed partial class XenoAbilityPreviewSystem
{
    [Dependency] private SharedRMCLagCompensationSystem _rmcLag = default!;

    private const float ContactSlop = 0.02f;
    private const float ContactStep = 0.05f;
    private const float LeapStep = 0.1f;
    private const float MaxThrowDistance = 20f;
    private const float StopSpeed = 0.05f;

    private readonly List<float> _steps = new();
    private readonly HashSet<EntityUid> _touching = new();
    private readonly HashSet<EntityUid> _startTouching = new();

    public readonly List<ThrowPath> Throws = new();

    private void AddKnockBack(EntityUid xeno, EntityUid target, ThrowData data, bool ignoreSize = false)
    {
        AddKnockBack(_transform.GetMapCoordinates(xeno).Position, target, data, ignoreSize);
    }

    private void AddKnockBack(Vector2 from, EntityUid target, ThrowData data, bool ignoreSize = false)
    {
        if (!ignoreSize && IsTooBig(target))
            return;

        var start = _transform.GetMapCoordinates(target);
        var delta = start.Position - from;
        if (delta.LengthSquared() > 0f)
            Throws.Add(GetThrow(target, start, delta.Normalized(), data with { Compensates = true }));
    }

    private ThrowPath GetThrow(EntityUid thrown, MapCoordinates start, Vector2 direction, ThrowData data)
    {
        var airborne = GetThrowSteps(thrown, start, direction, data);
        var reach = GetReach(airborne);
        RMCObstacleSlammingComponent? slamming = null;
        var slams = data.Slams &&
                    !HasComp<RMCObstacleSlamImmuneComponent>(thrown) &&
                    TryComp(thrown, out slamming);

        var path = FollowSteps(thrown, start, direction, slams ? airborne : 0, 0, out var contactStep);
        path = path with { Reach = reach };
        if (slamming == null ||
            path.Blocker is not { } obstacle ||
            contactStep >= airborne ||
            HasComp<RMCObstacleSlamCauserImmuneComponent>(obstacle) ||
            IsTooBig(thrown))
        {
            return path;
        }

        var away = path.End - _transform.GetMapCoordinates(obstacle).Position;
        if (away.LengthSquared() <= 0f)
            return path;

        var bounce = GetThrow(
            thrown,
            new MapCoordinates(path.End, start.MapId),
            away.Normalized(),
            new ThrowData(slamming.KnockbackPower, slamming.KnockBackSpeed, true, data.Stuns, Substep: GetSubstep(data, contactStep)));

        return path with { End = bounce.End };
    }

    private ThrowPath GetLeap(EntityUid leaper, MapCoordinates start, Vector2 direction, float range, int ignored)
    {
        _steps.Clear();
        for (var distance = LeapStep; distance < range; distance += LeapStep)
        {
            _steps.Add(distance);
        }

        _steps.Add(range);
        return FollowSteps(leaper, start, direction, 0, ignored, out _) with { Reach = range };
    }

    // has to match ThrowingSystem.TryThrow & the friction mobs get in the air & on the ground
    private int GetThrowSteps(EntityUid thrown, MapCoordinates start, Vector2 direction, ThrowData data)
    {
        _steps.Clear();
        if (data.Range <= 0f || data.Speed <= 0f)
            return 0;

        var substeps = _rmcLag.GetSubsteps();
        var frameTime = 1f / (_timing.TickRate * substeps);
        var minFriction = _config.GetCVar(CCVars.MinFriction);
        var tileFriction = _config.GetCVar(CCVars.TileFrictionModifier);
        var move = CompOrNull<MovementSpeedModifierComponent>(thrown);
        var airFriction = _config.GetCVar(_map.TryFindGridAt(start, out _, out _) ? CCVars.AirFriction : CCVars.OffgridFriction) *
                          (move?.BaseWeightlessFriction ?? 1f);
        var groundFriction = data.Stuns ?? CompOrNull<InputMoverComponent>(thrown) is not { CanMove: true }
            ? tileFriction * (move?.BaseFriction ?? 1f)
            : move?.FrictionNoInput ?? MovementSpeedModifierComponent.DefaultFrictionNoInput;

        var flyTime = data.Range / data.Speed;
        var speed = data.Speed;
        if (data.Compensates)
        {
            flyTime *= ThrowingSystem.FlyTimePercentage;
            speed = data.Range / (flyTime + 1f / (tileFriction * ThrowingSystem.TileFrictionMod));
        }

        var airborne = Math.Max(0, (int) MathF.Ceiling(flyTime * _timing.TickRate - 0.001f) * substeps - data.Substep);
        var distance = 0f;
        while (distance < MaxThrowDistance && (_steps.Count < airborne || speed > StopSpeed))
        {
            var friction = _steps.Count < airborne
                ? airFriction
                : groundFriction * GetTileFriction(start.Offset(direction * distance));

            speed *= Math.Clamp(1f - frameTime * Math.Max(minFriction, friction), 0f, 1f);
            distance += speed * frameTime;
            _steps.Add(distance);
        }

        return airborne;
    }

    private float GetTileFriction(MapCoordinates coordinates)
    {
        return _turf.TryGetTileRef(GetCoordinates(coordinates), out var tile)
            ? _turf.GetContentTileDefinition(tile.Value).Friction
            : 1f;
    }

    // contacts are found at the start of a substep, so the last airborne one is never checked
    private float GetReach(int airborne)
    {
        var last = Math.Min(airborne, _steps.Count) - 2;
        return last < 0 ? 0f : _steps[last];
    }

    private int GetSubstep(ThrowData data, int step)
    {
        return (data.Substep + step) % _rmcLag.GetSubsteps();
    }

    private int GetHitSubstep(ThrowData data, ThrowPath path)
    {
        var distance = Vector2.Distance(path.Start, path.End);
        return GetSubstep(data, _steps.FindIndex(step => step >= distance) + 1);
    }

    private ThrowPath FollowSteps(
        EntityUid thrown,
        MapCoordinates start,
        Vector2 direction,
        int slamSteps,
        int ignored,
        out int contactStep)
    {
        var hard = GetCollider(thrown, false, ignored);
        var slam = slamSteps > 0 ? GetCollider(thrown, true, ignored) : hard;

        _startTouching.Clear();
        GetBlocker(thrown, start, slam);
        _startTouching.UnionWith(_touching);

        var clear = 0f;
        for (contactStep = 1; contactStep <= _steps.Count; contactStep++)
        {
            var distance = _steps[contactStep - 1];
            if (distance - clear < ContactStep && contactStep < _steps.Count)
                continue;

            var collider = contactStep < slamSteps ? slam : hard;
            if (GetBlocker(thrown, start.Offset(direction * distance), collider) is not { } blocker)
            {
                clear = distance;
                continue;
            }

            while (distance - clear > ContactSlop)
            {
                var middle = (clear + distance) / 2f;
                if (GetBlocker(thrown, start.Offset(direction * middle), collider) is { } closer)
                {
                    distance = middle;
                    blocker = closer;
                }
                else
                {
                    clear = middle;
                }
            }

            return new ThrowPath(start.Position, start.Position + direction * clear, blocker);
        }

        return new ThrowPath(start.Position, start.Position + direction * clear, null);
    }

    private (PhysShapeCircle Shape, int Mask) GetCollider(EntityUid uid, bool sensors, int ignored)
    {
        var radius = 0f;
        var mask = 0;
        if (TryComp(uid, out FixturesComponent? fixtures))
        {
            foreach (var fixture in fixtures.Fixtures.Values)
            {
                var fixtureMask = fixture.CollisionMask & ~(int) CollisionGroup.MobCollision;
                if (fixtureMask == 0 || !fixture.Hard && !sensors)
                    continue;

                mask |= fixtureMask;
                radius = Math.Max(radius, GetRadius(fixture));
            }
        }

        return (new PhysShapeCircle(Math.Max(ContactSlop, radius - ContactSlop)), mask & ~ignored);
    }

    private EntityUid? GetBlocker(EntityUid thrown, MapCoordinates position, (PhysShapeCircle Shape, int Mask) collider)
    {
        _touching.Clear();
        _lookup.GetEntitiesIntersecting(
            position.MapId,
            collider.Shape,
            new Transform(position.Position, 0f),
            _touching,
            LookupFlags.Dynamic | LookupFlags.Static);

        EntityUid? closest = null;
        var closestDistance = float.MaxValue;
        foreach (var uid in _touching)
        {
            if (uid == thrown ||
                _startTouching.Contains(uid) ||
                HasComp<MobStateComponent>(uid) ||
                !_projectiles.Collides(uid, collider.Mask))
            {
                continue;
            }

            var distance = (_transform.GetMapCoordinates(uid).Position - position.Position).LengthSquared();
            if (distance >= closestDistance)
                continue;

            closest = uid;
            closestDistance = distance;
        }

        return closest;
    }

    private ThrowPath StopAtMob(
        EntityUid xeno,
        MapCoordinates start,
        ThrowPath path,
        Vector2 direction,
        Func<EntityUid, bool> stops,
        out EntityUid? hit,
        int sensor = 0)
    {
        hit = null;
        var length = Math.Min(path.Reach, Vector2.Distance(path.Start, path.End));

        _mobs.Clear();
        _lookup.GetEntitiesInRange(start, length + 1f, _mobs);
        foreach (var mob in _mobs)
        {
            if (mob.Owner == xeno ||
                HasComp<EntityActiveInvisibleComponent>(mob) ||
                HasComp<XenoNestedComponent>(mob) ||
                HasComp<BeingFiremanCarriedComponent>(mob) ||
                CompOrNull<PhysicsComponent>(mob) is not { CanCollide: true } ||
                !stops(mob))
            {
                continue;
            }

            var delta = _transform.GetMapCoordinates(mob).Position - start.Position;
            var along = Vector2.Dot(delta, direction);
            var across = (delta - direction * along).Length();
            var contact = GetContact(xeno, mob, sensor);
            if (along <= 0f || across >= contact)
                continue;

            var distance = Math.Max(0f, along - MathF.Sqrt(contact * contact - across * across));
            if (distance >= length)
                continue;

            length = distance;
            hit = mob;
        }

        return hit == null ? path : new ThrowPath(path.Start, path.Start + direction * length, null);
    }

    private float GetContact(EntityUid thrown, EntityUid mob, int sensor)
    {
        if (!TryComp(thrown, out FixturesComponent? ours) || !TryComp(mob, out FixturesComponent? theirs))
            return 0f;

        var contact = 0f;
        foreach (var fixture in ours.Fixtures.Values)
        {
            foreach (var other in theirs.Fixtures.Values)
            {
                var touches = other.Hard &&
                              ((fixture.CollisionMask & other.CollisionLayer) != 0 || (other.CollisionMask & fixture.CollisionLayer) != 0);

                if (touches || fixture.Hard && fixture.CollisionMask != 0 && (other.CollisionLayer & sensor) != 0)
                    contact = Math.Max(contact, GetRadius(fixture) + GetRadius(other));
            }
        }

        return contact;
    }

    private float GetRadius(EntityUid uid)
    {
        if (!TryComp(uid, out FixturesComponent? fixtures))
            return 0f;

        return fixtures.Fixtures.Values
            .Where(fixture => fixture.Hard)
            .Select(GetRadius)
            .DefaultIfEmpty(0f)
            .Max();
    }

    private static float GetRadius(Fixture fixture)
    {
        return fixture.Shape.ComputeAABB(new Transform(Vector2.Zero, 0f), 0).Width / 2f;
    }

    private bool IsTooBig(EntityUid uid)
    {
        return !_size.TryGetSize(uid, out var size) || size >= RMCSizes.Big;
    }

    public readonly record struct ThrowPath(Vector2 Start, Vector2 End, EntityUid? Blocker, float Reach = 0f);

    private readonly record struct ThrowData(
        float Range,
        float Speed,
        bool Compensates = false,
        bool? Stuns = null,
        bool Slams = false,
        int Substep = 0);
}
