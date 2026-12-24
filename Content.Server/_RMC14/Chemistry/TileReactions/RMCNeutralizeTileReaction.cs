using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using JetBrains.Annotations;
using Robust.Shared.Map;

namespace Content.Server._RMC14.Chemistry.TileReactions;

[UsedImplicitly]
[DataDefinition]
public sealed partial class RMCNeutralizeTileReaction : ITileReaction
{
    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        if (reactVolume <= FixedPoint2.Zero || tile.Tile.IsEmpty)
            return FixedPoint2.Zero;

        entityManager.System<RMCNeutralizeTileSystem>().NeutralizeTile(tile);
        return FixedPoint2.Zero;
    }
}
