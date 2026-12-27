using System.Numerics;
using Content.Shared._RMC14.Xenonids.Effects;
using Content.Shared.Interaction;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Telegraph;

public sealed partial class XenoTelegraphSystem : EntitySystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private XenoEffectSystem _xenoEffect = default!;

    private readonly List<MapCoordinates> _cells = new();

    public void SpawnBoxTelegraph(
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

        _xenoEffect.SpawnEffects(user, effects);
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
}
