using Content.Shared.EntityEffects;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Chemistry.Generation;

public sealed partial class RMCFumingReactionSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private RMCReactionIndicatorSystem _indicator = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<ExecuteEntityEffectEvent<RMCFumingReactionEffect>>(OnFumingReaction);
    }

    private void OnFumingReaction(ref ExecuteEntityEffectEvent<RMCFumingReactionEffect> args)
    {
        if (!_indicator.TryGetContext(args, out var context))
            return;

        var container = context.Container;
        if (HasComp<RMCPendingFumesComponent>(container))
            return;

        var effect = args.Effect;
        var pending = AddComp<RMCPendingFumesComponent>(container);
        pending.ReleaseAt = _timing.CurTime + effect.Delay;
        pending.Solution = context.Solution;
        pending.Smoke = effect.Smoke;
        pending.Duration = effect.Duration;
        pending.MinSize = effect.MinSize;
        pending.MaxSize = effect.MaxSize;
        pending.SizeToRadius = effect.SizeToRadius;
        pending.BubblesSound = effect.BubblesSound;
        pending.ReleaseSound = effect.ReleaseSound;
        Dirty(container, pending);

        _audio.PlayPvs(effect.WarningSound, container);
        _popup.PopupEntity($"{Name(container)} starts to give heavy fumes from its contents!", container, PopupType.MediumCaution);
    }
}
