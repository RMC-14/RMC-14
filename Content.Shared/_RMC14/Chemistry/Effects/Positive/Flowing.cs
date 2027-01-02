using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Chemistry.Effects.Positive;

public sealed partial class Flowing : RMCChemicalEffect
{
    public override string Abbreviation => "FLW";

    protected override string ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        return "The opposite of viscous - tends to spill everywhere, expanding the radius of a chemical fire.";
    }

    public override bool IsFireSupplement => true;

    public override void ModifyFireStats(ref RMCFireStatsBuilder stats, float level)
    {
        stats.Radius += 2f * level;
        stats.IntensityMod += -0.05f * level;
        stats.DurationMod += -0.05f * level;
        stats.RadiusMod += 0.05f * level;
        stats.HasFireProperty = true;
    }
}
