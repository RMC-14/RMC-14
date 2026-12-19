using Content.Shared.Damage;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Chemistry.Effects.Negative;

public sealed partial class Biocidic : RMCChemicalEffect
{
    public override string Abbreviation => "BCD";

    protected override string ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        return Loc.GetString("rmc-reagent-effect-guidebook-biocidic",
            ("potency", PotencyPerSecond.ToString()),
            ("potencyX2", (PotencyPerSecond * 2).ToString()),
            ("potencyX5", (PotencyPerSecond * 5).ToString()));
    }

    protected override void Tick(DamageableSystem damageable, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        // TODO RMC14 one limb at random
        TryChangeDamage(args, BluntType, potency);
    }

    protected override void TickOverdose(DamageableSystem damageable, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        // TODO RMC14 one limb at random
        TryChangeDamage(args, BluntType, potency * 2);
    }

    protected override void TickCriticalOverdose(DamageableSystem damageable, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        // TODO RMC14 one limb at random
        TryChangeDamage(args, BluntType, potency * 5);
    }
}
