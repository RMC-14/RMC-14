using Content.Shared.EntityEffects;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Chemistry.Generation;

public sealed partial class RMCExothermicReactionSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private RMCReactionIndicatorSystem _indicator = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<ExecuteEntityEffectEvent<RMCExothermicReactionEffect>>(OnExothermicReaction);
    }

    private void OnExothermicReaction(ref ExecuteEntityEffectEvent<RMCExothermicReactionEffect> args)
    {
        if (!_indicator.TryGetContext(args, out var context))
            return;

        var effect = args.Effect;
        var container = context.Container;
        if (context.Source is { } source && source.GetTotalPrototypeQuantity(effect.Coolant) >= context.Created)
        {
            _popup.PopupEntity($"{Name(container)} starts to boil before settling down.", container, PopupType.Small);
            return;
        }

        if (HasComp<RMCPendingCombustionComponent>(container) ||
            !_indicator.TryGetTileCoordinates(container, out var coordinates))
        {
            return;
        }

        var steps = (int) MathF.Floor(Math.Max(context.Multiplier.Float() / effect.MultiplierPerStep, 0));
        var pending = AddComp<RMCPendingCombustionComponent>(container);
        pending.ReleaseAt = _timing.CurTime + effect.Delay;
        pending.Coordinates = coordinates.Value;
        pending.Radius = effect.BaseRadius + steps;
        pending.Intensity = effect.BaseIntensity + steps;
        pending.Duration = effect.Duration;
        pending.Color = _indicator.GetBurnColor(context.Result, effect.FallbackColor);
        pending.Sound = effect.CombustSound;
        Dirty(container, pending);

        SpawnAttachedTo(effect.Smoke, coordinates.Value);
        _audio.PlayPvs(effect.WarningSound, container);
        _popup.PopupEntity($"{Name(container)} starts to smoke heavily!", container, PopupType.MediumCaution);
    }
}
