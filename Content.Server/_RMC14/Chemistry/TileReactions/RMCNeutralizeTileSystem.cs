using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Xenonids.Acid;
using Robust.Shared.Map;

namespace Content.Server._RMC14.Chemistry.TileReactions;

public sealed class RMCNeutralizeTileSystem : EntitySystem
{
    [Dependency] private readonly SharedXenoAcidSystem _acid = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;

    private readonly HashSet<EntityUid> _intersecting = new();

    public void NeutralizeTile(TileRef tile)
    {
        _intersecting.Clear();
        _lookup.GetLocalEntitiesIntersecting(tile.GridUid, tile.GridIndices, _intersecting);
        foreach (var uid in _intersecting)
        {
            if (HasComp<TileFireComponent>(uid))
            {
                QueueDel(uid);
                continue;
            }

            if (_acid.IsMelted(uid))
                _acid.RemoveAcid(uid);
        }
    }
}
