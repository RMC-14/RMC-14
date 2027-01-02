using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Chemistry.Effects.Special;

public sealed partial class Encrypted : RMCChemicalEffect
{
    public override string Abbreviation => "ENC";

    protected override string ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        return "This extremely complex chemical structure contains a cipher that appears to be missing a few parts to complete the process.";
    }
}
