using Content.Shared._RMC14.Line;
using Content.Shared.Coordinates;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Effects;

public sealed partial class XenoEffectSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    private static readonly (Vector2i Offset, XenoTelegraphPerimeterEdges Edge)[] Cardinals =
    {
        (Vector2i.Up, XenoTelegraphPerimeterEdges.North),
        (Vector2i.Down, XenoTelegraphPerimeterEdges.South),
        (Vector2i.Right, XenoTelegraphPerimeterEdges.East),
        (Vector2i.Left, XenoTelegraphPerimeterEdges.West),
    };

    private readonly HashSet<Vector2i> _footprint = new();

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

        // ignore stops from an older windup
        if (TryComp(user, out XenoWindupEffectsComponent? windup) && windup.StartTick == ev.WindupTick)
            DeleteWindupEffects((user, windup));
    }

    public List<TileRef> GetArea(EntityUid origin, int radius, bool unobstructed = false)
    {
        var area = new List<TileRef>();
        if (!TryGetCenter(origin, out var grid, out var center))
            return area;

        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                if (x == 0 && y == 0)
                    continue;

                if (!_map.TryGetTileRef(grid, grid.Comp, center + new Vector2i(x, y), out var tile) ||
                    tile.Tile.IsEmpty)
                {
                    continue;
                }

                if (unobstructed &&
                    !_interaction.InRangeUnobstructed(origin, _turf.GetTileCenter(tile), radius * 1.5f))
                {
                    continue;
                }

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

    public void SpawnTiles(EntityUid user, List<TileRef> area, EntProtoId effect)
    {
        var effects = new List<XenoEffect>(area.Count);
        foreach (var tile in area)
        {
            effects.Add(new XenoEffect(effect, GetNetCoordinates(_turf.GetTileCenter(tile))));
        }

        RaiseEffects(user, effects);
    }

    public void SpawnRadial(EntityUid user, List<TileRef> area, EntProtoId emblem, EntProtoId perimeter)
    {
        if (!TryGetCenter(user, out var grid, out var center))
            return;

        _footprint.Clear();
        _footprint.Add(center);
        foreach (var tile in area)
        {
            _footprint.Add(tile.GridIndices);
        }

        var effects = new List<XenoEffect>
        {
            new(emblem, GetNetCoordinates(_map.GridTileToLocal(grid, grid.Comp, center))),
        };

        foreach (var indices in _footprint)
        {
            var edges = GetPerimeterEdges(_footprint, indices);
            if (edges == XenoTelegraphPerimeterEdges.None)
                continue;

            var coordinates = GetNetCoordinates(_map.GridTileToLocal(grid, grid.Comp, indices));
            effects.Add(new XenoEffect(perimeter, coordinates, Edges: edges));
        }

        RaiseEffects(user, effects);
    }

    public static XenoTelegraphPerimeterEdges GetPerimeterEdges(IReadOnlySet<Vector2i> tiles, Vector2i indices)
    {
        var edges = XenoTelegraphPerimeterEdges.None;
        foreach (var (offset, edge) in Cardinals)
        {
            if (!tiles.Contains(indices + offset))
                edges |= edge;
        }

        return edges;
    }

    public void SpawnLine(EntityUid user, List<LineTile> tiles, EntProtoId segment, EntProtoId tip)
    {
        var origin = _transform.GetMoverCoordinates(user);
        var previous = origin.Position;
        var effects = new List<XenoEffect>(tiles.Count);
        for (var i = 0; i < tiles.Count; i++)
        {
            var coordinates = _transform.ToCoordinates(origin.EntityId, tiles[i].Coordinates);
            var rotation = (coordinates.Position - previous).ToWorldAngle();
            var id = i == tiles.Count - 1 ? tip : segment;
            effects.Add(new XenoEffect(id, GetNetCoordinates(coordinates), rotation));
            previous = coordinates.Position;
        }

        RaiseEffects(user, effects);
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

            if (effect.Edges != XenoTelegraphPerimeterEdges.None)
                _appearance.SetData(spawned, XenoTelegraphPerimeterVisuals.Edges, (int) effect.Edges);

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
