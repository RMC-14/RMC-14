using Content.Shared._RMC14.Emote;
using Content.Shared.Damage;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared.Chat.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Chemistry.Effects.Negative;

public sealed partial class Hypoxemic : RMCChemicalEffect
{
    private static readonly ProtoId<EmotePrototype> GaspEmote = "Gasp";

    public override string Abbreviation => "HPX";

    protected override string ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        return Loc.GetString("rmc-reagent-effect-guidebook-hypoxemic",
            ("potencyX2", (PotencyPerSecond * 2).ToString()),
            ("potency", PotencyPerSecond.ToString()),
            ("potencyX5", (PotencyPerSecond * 5).ToString()));
    }

    protected override void Tick(DamageableSystem damageable, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        TryChangeDamage(args, AsphyxiationType, potency * 2);

        var emoteSystem = System<SharedRMCEmoteSystem>(args);
        if (ProbHundred(10))
            emoteSystem.TryEmoteWithChat(args.TargetEntity, GaspEmote, hideLog: true, ignoreActionBlocker: true, forceEmote: true);
    }

    protected override void TickOverdose(DamageableSystem damageable, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        TryChangeDamage(args, BluntType, potency);
        TryChangeDamage(args, PoisonType, potency);
        TryChangeDamage(args, AsphyxiationType, potency * 5);
    }

    protected override void TickCriticalOverdose(DamageableSystem damageable, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        TryChangeDamage(args, BluntType, potency * 5);
        TryChangeDamage(args, PoisonType, potency * 2);
    }
}
