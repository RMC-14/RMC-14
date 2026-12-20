using Content.Server.Fluids.EntitySystems;
using Content.Shared._RMC14.Chemistry.Reagent;
using Content.Shared._RMC14.Weapons.Ranged.Flamer;
using Content.Shared.Chemistry.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._RMC14.Weapons.Ranged.Flamer;

public sealed class RMCFlamerSmokeSystem : EntitySystem
{
    [Dependency] private readonly RMCReagentSystem _rmcReagent = default!;
    [Dependency] private readonly SmokeSystem _smoke = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var time = _timing.CurTime;
        var chains = EntityQueryEnumerator<RMCFlamerChainComponent>();
        while (chains.MoveNext(out var uid, out var comp))
        {
            if (!comp.Smoke)
                continue;

            if (comp.Tiles.Count == 0)
            {
                QueueDel(uid);
                continue;
            }

            foreach (var tile in comp.Tiles)
            {
                if (time < tile.At)
                    continue;

                comp.Tiles.Remove(tile);
                var index = comp.TilesPlaced++;

                // cm13 skips the first tile entirely & shrinks the 2nd to a tiny burst
                if (index != 0 && _rmcReagent.TryIndex(comp.Reagent, out var reagent))
                {
                    var cloud = Spawn(comp.Spawn, tile.Coordinates);
                    var solution = new Solution(reagent.ID, comp.SmokeUnitsPerTile);
                    var spread = index == 1 ? 0 : comp.SmokeSpread;
                    _smoke.StartSmoke(cloud, solution, comp.SmokeDuration, spread);
                }

                break;
            }
        }
    }
}
