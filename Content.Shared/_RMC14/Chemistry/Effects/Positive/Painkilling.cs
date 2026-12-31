using Content.Shared.Damage;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.Prototypes;
using Content.Shared._RMC14.Medical.Pain;

namespace Content.Shared._RMC14.Chemistry.Effects.Positive;

public sealed partial class Painkilling : RMCChemicalEffect
{
    private const float PAIN_REDUCTION_MULT = 40;

    private static readonly EntProtoId<StatusEffectComponent> SeeingRainbows = "StatusEffectSeeingRainbow";

    public override string Abbreviation => "PNK";

    protected override string ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        return Loc.GetString("reagent-effect-guidebook-painkilling",
            ("pain", Potency * PAIN_REDUCTION_MULT),
            ("toxin", PotencyPerSecond),
            ("hall-seconds", Potency * 2));
    }

    // TODO: opiate receptor deficiency
    protected override void Tick(DamageableSystem damageable, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        if (TryComp<PainComponent>(args, out var painComp))
        {
            var painSystem = System<PainSystem>(args);
            painSystem.AddPainModifier((args.TargetEntity, painComp), TimeSpan.FromSeconds(args.Scale.Float()), Potency * PAIN_REDUCTION_MULT, PainModifierType.PainReduction);
        }
    }

    // TODO: opiate receptor deficiency
    protected override void TickOverdose(DamageableSystem damageable, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        var status = System<SharedStatusEffectsSystem>(args);
        status.TrySetStatusEffectDuration(args.TargetEntity, SeeingRainbows, TimeSpan.FromSeconds(Potency * 2));

        var damage = new DamageSpecifier();
        damage.DamageDict[PoisonType] = potency * 2; // potency * delta_time at 13, delta_time cancels the effect that ticks at 13 are 2 times slower than at 14
        damageable.TryChangeDamage(args.TargetEntity, damage, true, interruptsDoAfters: false);
    }

    // TODO: opiate receptor deficiency, damage to liver and brain
    protected override void TickCriticalOverdose(DamageableSystem damageable, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        var damage = new DamageSpecifier();
        damage.DamageDict[AsphyxiationType] = 1.5; // literally constant 3 from 13 divided by two because tics of reagents at 14 2 times faster
        damageable.TryChangeDamage(args.TargetEntity, damage, true, interruptsDoAfters: false);
    }
}
