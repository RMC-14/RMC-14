using Content.Shared.Damage;
using Content.Shared.EntityEffects;
using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Chemistry.Effects.Neutral;

public sealed partial class Psychostimulating : RMCChemicalEffect
{
    public override string Abbreviation => "PST";

    private static readonly EntProtoId ConfusedStatus = "RMCStatusEffectConfused";
    private static readonly EntProtoId<StatusEffectComponent> Hallucination = "RMCStatusEffectHallucination";
    private static readonly TimeSpan ReductionDelay = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan HallucinationCap = TimeSpan.FromSeconds(200);

    protected override string ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        return "Stimulates psychological functions, causing increased awareness, focus, and anti-depressing effects.";
    }

    protected override void Tick(DamageableSystem damageable, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        if (args.Reagent is not { } reagent || args.Source is not { } source)
            return;

        var entities = args.EntityManager;
        var target = args.TargetEntity;
        var timing = IoCManager.Resolve<IGameTiming>();
        var popup = entities.System<SharedPopupSystem>();
        var throttle = entities.EnsureComponent<PsychostimulatingThrottleComponent>(target);

        var max = Potency is not (1f or 2f or 3f);
        var (stableMsg, unstableMsg) = Potency switch
        {
            1f => ("Your mind feels stable... a little stable.", "Your mind feels a little less stable..."),
            2f => ("Your mind feels focused and undivided.", "You lose focus..."),
            3f => ("Your mind feels much more stable.", "Your mind feels much less stable..."),
            _ => ("Your mind feels perfectly focused.", "You lose your perfect focus..."),
        };

        if (source.GetTotalPrototypeQuantity(reagent.ID) <= FixedPoint2.New(0.1))
        {
            if (throttle.NextReduction.Remove(reagent.ID))
                popup.PopupEntity(unstableMsg, target, target, PopupType.SmallCaution);

            return;
        }

        if (throttle.NextReduction.TryGetValue(reagent.ID, out var next) && timing.CurTime <= next)
            return;

        throttle.NextReduction[reagent.ID] = timing.CurTime + ReductionDelay;
        popup.PopupEntity(stableMsg, target, target);

        var status = entities.System<SharedStatusEffectsSystem>();
        if (max)
            status.TryRemoveStatusEffect(target, ConfusedStatus);
        else
            status.TryAddTime(target, ConfusedStatus, TimeSpan.FromSeconds(-2f * Potency));
    }

    // TODO RMC14: brain damage on overdose - 0.5 * potency * delta_time (potency per 2s tick)

    protected override void TickCriticalOverdose(DamageableSystem damageable, FixedPoint2 potency, EntityEffectReagentArgs args)
    {
        var status = args.EntityManager.System<SharedStatusEffectsSystem>();
        var timing = IoCManager.Resolve<IGameTiming>();
        if (status.TryGetTime(args.TargetEntity, Hallucination, out var time) &&
            time.EndEffectTime is { } end &&
            end - timing.CurTime > HallucinationCap)
        {
            status.TrySetStatusEffectDuration(args.TargetEntity, Hallucination, HallucinationCap);
        }

        // TODO RMC14: brain damage on critical overdose - 5 * potency brain damage per 2s tick
    }
}

[RegisterComponent]
[Access(typeof(Psychostimulating))]
public sealed partial class PsychostimulatingThrottleComponent : Component
{
    [DataField]
    public Dictionary<string, TimeSpan> NextReduction = new();
}
