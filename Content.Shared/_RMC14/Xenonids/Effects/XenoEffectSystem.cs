using System.Numerics;
using Content.Shared._RMC14.Line;
using Content.Shared._RMC14.Map;
using Content.Shared.Coordinates;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Effects;

public sealed partial class XenoEffectSystem : EntitySystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    public const float TargetRadius = 0.35f;
    private const float SegmentStart = 0.5f;
    private const float SegmentHalfLength = 0.5f;
    // corner to corner
    private const float DiagonalSegmentHalfLength = 0.625f;

    private static readonly TimeSpan SegmentDelay = TimeSpan.FromSeconds(0.03);

    private readonly List<MapCoordinates> _cells = new();
    private readonly List<Vector2> _segments = new();

    public override void Initialize()
    {
        SubscribeLocalEvent<XenoWindupEffectsComponent, ComponentShutdown>(OnWindupShutdown);

        if (_net.IsServer)
            return;

        SubscribeNetworkEvent<XenoEffectsEvent>(OnEffects);
        SubscribeNetworkEvent<XenoStopWindupEffectsEvent>(OnStopWindupEffects);
    }

    private void OnWindupShutdown(Entity<XenoWindupEffectsComponent> ent, ref ComponentShutdown args)
    {
        DeleteWindupEffects(ent);
    }

    private void OnEffects(XenoEffectsEvent ev)
    {
        SpawnLocal(GetEntity(ev.User), ev.Effects, ev.WindupTick);
    }

    private void OnStopWindupEffects(XenoStopWindupEffectsEvent ev)
    {
        var user = GetEntity(ev.User);

        // ignore stops from an older windup, the server can start it later than the predicted tick
        if (TryComp(user, out XenoWindupEffectsComponent? windup) && ev.WindupTick >= windup.StartTick)
            DeleteWindupEffects((user, windup));
    }

    public List<TileRef> GetCircleArea(EntityUid origin, float range, bool unobstructed = false)
    {
        var area = new List<TileRef>();
        if (!TryGetCenter(origin, out var grid, out var center))
            return area;

        var reach = range + TargetRadius;
        var radius = (int) MathF.Ceiling(reach);
        var originPos = _transform.GetWorldPosition(origin);
        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                if (x == 0 && y == 0)
                    continue;

                var indices = center + new Vector2i(x, y);
                if ((_map.GridTileToWorldPos(grid, grid.Comp, indices) - originPos).Length() > reach)
                    continue;

                if (!_map.TryGetTileRef(grid, grid.Comp, indices, out var tile) || tile.Tile.IsEmpty)
                    continue;

                if (unobstructed && !_interaction.InRangeUnobstructed(origin, _turf.GetTileCenter(tile), reach))
                    continue;

                area.Add(tile);
            }
        }

        return area;
    }

    public void SpawnAt(EntityUid user, EntityCoordinates coordinates, EntProtoId effect)
    {
        RaiseEffects(user, new List<XenoEffect> { new(effect, GetNetCoordinates(coordinates)) });
    }

    public void SpawnEffects(EntityUid user, List<XenoEffect> effects, bool predicted = true)
    {
        RaiseEffects(user, effects, predicted);
    }

    public void SpawnAttached(EntityUid user, EntityUid target, EntProtoId effect, bool predicted = true)
    {
        var coordinates = GetNetCoordinates(target.ToCoordinates());
        RaiseEffects(user, new List<XenoEffect> { new(effect, coordinates) }, predicted);
    }

    public void SpawnCircle(EntityUid user, EntProtoId? emblem, EntProtoId circle, float range)
    {
        var coordinates = GetNetCoordinates(_transform.GetMoverCoordinates(user));
        var effects = new List<XenoEffect> { new(circle, coordinates, Radius: range) };
        if (emblem is { } id)
            effects.Add(new XenoEffect(id, coordinates));

        RaiseEffects(user, effects);
    }

    public void SpawnBox(
        EntityUid user,
        EntProtoId effect,
        Box2Rotated box,
        MapId map,
        float? range = null,
        CollisionGroup? collisionMask = null)
    {
        _cells.Clear();
        GetBoxCells(user, box, map, _cells, range, collisionMask);

        var parent = _transform.GetMoverCoordinates(user).EntityId;
        var rotation = box.Rotation - _transform.GetWorldRotation(parent);
        var effects = new List<XenoEffect>(_cells.Count);
        foreach (var cell in _cells)
        {
            var netCoordinates = GetNetCoordinates(_transform.ToCoordinates(parent, cell));
            effects.Add(new XenoEffect(effect, netCoordinates, rotation));
        }

        RaiseEffects(user, effects);
    }

    public void GetBoxCells(
        EntityUid user,
        Box2Rotated box,
        MapId map,
        List<MapCoordinates> cells,
        float? range = null,
        CollisionGroup? collisionMask = null)
    {
        var size = box.Box.Size;
        var cellsX = Math.Max(1, (int) MathF.Round(size.X));
        var cellsY = Math.Max(1, (int) MathF.Round(size.Y));
        var cell = new Vector2(size.X / cellsX, size.Y / cellsY);

        for (var x = 0; x < cellsX; x++)
        {
            for (var y = 0; y < cellsY; y++)
            {
                var local = box.Box.BottomLeft + cell * new Vector2(x + 0.5f, y + 0.5f);
                var world = box.Origin + box.Rotation.RotateVec(local - box.Origin);
                var coordinates = new MapCoordinates(world, map);
                if (range != null && !IsReachable(user, coordinates, range.Value, collisionMask))
                    continue;

                cells.Add(coordinates);
            }
        }
    }

    private bool IsReachable(EntityUid user, MapCoordinates coordinates, float range, CollisionGroup? collisionMask)
    {
        return collisionMask == null
            ? _interaction.InRangeUnobstructed(user, coordinates, range)
            : _interaction.InRangeUnobstructed(user, coordinates, range, collisionMask.Value);
    }

    public void SpawnLine(EntityUid user, MapCoordinates target, EntProtoId segment, EntProtoId tip, EntProtoId shortTip)
    {
        var origin = _transform.GetMoverCoordinates(user);
        var end = _transform.ToCoordinates(origin.EntityId, target).Position;
        var rotation = (end - origin.Position).ToWorldAngle();
        GetLineSegments(origin.Position, end, _segments, out var isShort);
        if (isShort)
            tip = shortTip;

        var effects = new List<XenoEffect>(_segments.Count);
        for (var i = 0; i < _segments.Count; i++)
        {
            var id = i == _segments.Count - 1 ? tip : segment;
            effects.Add(new XenoEffect(id, GetNetCoordinates(origin.WithPosition(_segments[i])), rotation, Delay: SegmentDelay * i));
        }

        RaiseEffects(user, effects);
    }

    public MapCoordinates GetLineEnd(MapCoordinates start, MapCoordinates target, List<LineTile> tiles, EntityUid? blocker)
    {
        var delta = target.Position - start.Position;
        var length = delta.Length();
        if (blocker == null || tiles.Count == 0 || length <= 0f)
            return target;

        var direction = delta / length;
        // blocked lines keep their aim but stop level with the last tile reached
        var reach = Vector2.Dot(tiles[^1].Coordinates.Position - start.Position, direction);
        return start.Offset(direction * Math.Clamp(reach, 0f, length));
    }

    public void GetLineSegments(Vector2 start, Vector2 end, List<Vector2> segments, out bool isShort)
    {
        segments.Clear();
        isShort = false;

        var delta = end - start;
        var length = delta.Length();
        if (length <= 0f)
            return;

        var direction = delta / length;
        var half = delta.ToWorldAngle().GetDir().IsCardinal() ? SegmentHalfLength : DiagonalSegmentHalfLength;
        var tip = length - half;
        var first = SegmentStart + half;
        isShort = length <= first + 0.01f;

        var spacing = half * 2f;
        var gaps = (int) MathF.Ceiling((tip - first) / spacing - 0.01f);
        // keeps the first piece behind the tip so they dont stack on short lines
        first = Math.Min(first, tip - half);
        for (var i = 0; i < gaps; i++)
        {
            segments.Add(start + direction * Math.Max(first, tip - spacing * (gaps - i)));
        }

        segments.Add(start + direction * tip);
    }

    public void SpawnScattered(EntityUid user, List<TileRef> area, EntProtoId effect, int min, int max)
    {
        var tiles = new List<TileRef>(area);
        var amount = Math.Min(_random.Next(min, max + 1), tiles.Count);
        var effects = new List<XenoEffect>(amount);
        for (var i = 0; i < amount; i++)
        {
            var tile = _random.PickAndTake(tiles);
            effects.Add(new XenoEffect(effect, GetNetCoordinates(_turf.GetTileCenter(tile))));
        }

        RaiseEffects(user, effects);
    }

    public void SpawnWindup(EntityUid user, List<LineTile> tiles, EntProtoId effect)
    {
        var parent = _transform.GetMoverCoordinates(user).EntityId;
        var effects = new List<XenoEffect>(tiles.Count);
        foreach (var tile in tiles)
        {
            var coordinates = _transform.ToCoordinates(parent, tile.Coordinates);
            effects.Add(new XenoEffect(effect, GetNetCoordinates(coordinates)));
        }

        RaiseEffects(user, effects, windup: true);
    }

    public void SpawnWindupCircle(EntityUid user, EntProtoId circle, float range, TimeSpan duration)
    {
        var coordinates = GetNetCoordinates(user.ToCoordinates());
        var effects = new List<XenoEffect> { new(circle, coordinates, Radius: range, Duration: duration) };
        RaiseEffects(user, effects, windup: true);
    }

    public void StopWindup(EntityUid user)
    {
        if (_net.IsServer)
        {
            if (!TryComp(user, out XenoWindupEffectsComponent? serverWindup))
                return;

            var filter = Filter.Pvs(user, entityManager: EntityManager);
            RaiseNetworkEvent(new XenoStopWindupEffectsEvent(GetNetEntity(user), serverWindup.StartTick), filter);
            return;
        }

        if (CanPredict(user) && TryComp(user, out XenoWindupEffectsComponent? windup))
            DeleteWindupEffects((user, windup));
    }

    private void RaiseEffects(EntityUid user, List<XenoEffect> effects, bool predicted = true, bool windup = false)
    {
        if (effects.Count == 0)
            return;

        GameTick? windupTick = windup ? _timing.CurTick : null;
        if (_net.IsClient)
        {
            if (predicted && CanPredict(user))
                SpawnLocal(user, effects, windupTick);

            return;
        }

        if (windupTick is { } tick)
            EnsureComp<XenoWindupEffectsComponent>(user).StartTick = tick;

        var filter = Filter.Pvs(user, entityManager: EntityManager);
        if (predicted)
            filter.RemoveWhereAttachedEntity(e => e == user);

        RaiseNetworkEvent(new XenoEffectsEvent(GetNetEntity(user), effects, windupTick), filter);
    }

    public bool CanPredict(EntityUid user)
    {
        return _timing.IsFirstTimePredicted && !_timing.ApplyingState && _player.LocalEntity == user;
    }

    private void SpawnLocal(EntityUid user, List<XenoEffect> effects, GameTick? windupTick)
    {
        XenoWindupEffectsComponent? windup = null;
        if (windupTick is { } tick && Exists(user))
        {
            windup = EnsureComp<XenoWindupEffectsComponent>(user);
            DeleteWindupEffects((user, windup));
            windup.StartTick = tick;
        }

        foreach (var effect in effects)
        {
            var coordinates = GetCoordinates(effect.Coordinates);
            if (!coordinates.IsValid(EntityManager))
                continue;

            var spawned = SpawnAttachedTo(effect.Id, coordinates);
            _transform.SetLocalRotationNoLerp(spawned, effect.Rotation);

            if (effect.Radius > 0f && TryComp(spawned, out XenoTelegraphCircleComponent? circle))
            {
                circle.Radius = effect.Radius;
                circle.RotationEnd = _timing.CurTime + effect.Duration;
                circle.RotationDuration = effect.Duration;
            }

            if (TryComp(spawned, out XenoEffectFadeComponent? fade) &&
                TryComp(spawned, out TimedDespawnComponent? despawn))
            {
                fade.StartTime = _timing.CurTime + effect.Delay;
                fade.EndTime = _timing.CurTime + TimeSpan.FromSeconds(despawn.Lifetime);
            }

            windup?.Effects.Add(spawned);
        }
    }

    private void DeleteWindupEffects(Entity<XenoWindupEffectsComponent> ent)
    {
        foreach (var effect in ent.Comp.Effects)
        {
            QueueDel(effect);
        }

        ent.Comp.Effects.Clear();
    }

    private bool TryGetCenter(EntityUid origin, out Entity<MapGridComponent> grid, out Vector2i center)
    {
        grid = default;
        center = default;

        var coordinates = _transform.GetMoverCoordinates(origin);
        if (_transform.GetGrid(coordinates) is not { } gridId || !TryComp(gridId, out MapGridComponent? gridComp))
            return false;

        grid = (gridId, gridComp);
        center = _map.TileIndicesFor(gridId, gridComp, coordinates);
        return true;
    }
}
