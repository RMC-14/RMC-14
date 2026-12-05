using Content.Shared._RMC14.Mortar;
using Robust.Shared.Prototypes;

namespace Content.Client._RMC14.TacticalMap;

public static class TacticalMapRadiusPreview
{
    private static readonly EntProtoId MortarKit = "RMCMortarKit";

    public static (int Min, int Max) GetMortarRange(IPrototypeManager prototypes, IComponentFactory factory, (int Min, int Max) fallback)
    {
        if (!prototypes.TryIndex(MortarKit, out var proto) ||
            !proto.TryGetComponent(out MortarComponent? mortar, factory))
        {
            return fallback;
        }

        var min = Math.Max(0, mortar.MinimumRange);
        var max = Math.Max(min, mortar.MaximumRange);
        return max > 0 ? (min, max) : fallback;
    }
}
