using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Chemistry.Effects.Special;

public sealed partial class Regulating : RMCChemicalEffect
{
    public override string Abbreviation => "REG";

    protected override string ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        return "This chemical regulates its own metabolization and can never cause an overdose.";
    }
}
