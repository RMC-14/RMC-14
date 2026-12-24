using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Chemistry.Effects.Special;

public sealed partial class Optimized : RMCChemicalEffect
{
    public override string Abbreviation => "OPM";

    protected override string ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        return "This chemical's molecule is structured differently, resulting in a more efficient synthesis process. Yields 3 units per synthesis instead of 1.";
    }
}
