using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Chemistry.Effects.Special;

public sealed partial class Duration : RMCChemicalEffect
{
    public override string Abbreviation => "DUR";

    protected override string ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        return "Controls the duration of a chemical fire, using unknown means.";
    }

    public override bool IsFireSupplement => true;

    public override void ModifyFireStats(ref RMCFireStatsBuilder stats, float level)
    {
        stats.Duration += level;
        stats.DurationMod += 0.1f * level;
    }
}
