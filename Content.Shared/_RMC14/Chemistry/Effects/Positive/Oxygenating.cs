using Content.Shared._RMC14.Body;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Chemistry.Effects.Positive;

public sealed partial class Oxygenating : RMCChemicalEffect
{
    private static readonly ProtoId<ReagentPrototype> Lexorin = "RMCLexorin";

    public override string Abbreviation => "OXG";

    protected override string ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        var healing = Potency >= 3
            ? Loc.GetString("rmc-reagent-effect-guidebook-oxygenating-heal-all", ("potency", PotencyPerSecond.ToString()))
            : Loc.GetString("rmc-reagent-effect-guidebook-oxygenating-heal", ("potency", PotencyPerSecond.ToString()));

        var overdose = Loc.GetString("rmc-reagent-effect-guidebook-oxygenating-overdose",
            ("potency", PotencyPerSecond.ToString()),
            ("potencyX2", (PotencyPerSecond * 2).ToString()),
            ("potencyHalf", (PotencyPerSecond * 0.5).ToString()));

        return $"{healing}\n{overdose}";
    }

    protected override void Tick(DamageableSystem damageable, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        var amount = Potency >= 3 ? 99999 : potency;
        TryHealDamageGroup(args, AirlossGroup, amount);

        var rmcBloodstream = System<SharedRMCBloodstreamSystem>(args);
        rmcBloodstream.RemoveBloodstreamChemical(args.TargetEntity, Lexorin, potency);
    }

    protected override void TickOverdose(DamageableSystem damageable, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        TryChangeDamage(args, PoisonType, potency * 0.5f);
    }

    protected override void TickCriticalOverdose(DamageableSystem damageable, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        TryChangeDamage(args, BluntType, potency);
        TryChangeDamage(args, PoisonType, potency * 2f);
    }
}
