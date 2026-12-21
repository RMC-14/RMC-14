using Content.Shared._RMC14.Hallucination;
using Content.Shared.StatusEffectNew;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Client._RMC14.Hallucination;

public sealed class RMCHallucinationShadowEyesSystem : EntitySystem
{
    [Dependency] private readonly IOverlayManager _overlays = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IRobustRandom _random = default!;

    private RMCHallucinationShadowEyesOverlay _overlay = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RMCHallucinationShadowEyesComponent, StatusEffectAppliedEvent>(OnApplied);
        SubscribeLocalEvent<RMCHallucinationShadowEyesComponent, StatusEffectRemovedEvent>(OnRemoved);
        SubscribeLocalEvent<RMCHallucinationShadowEyesComponent, StatusEffectRelayedEvent<LocalPlayerAttachedEvent>>(OnPlayerAttached);
        SubscribeLocalEvent<RMCHallucinationShadowEyesComponent, StatusEffectRelayedEvent<LocalPlayerDetachedEvent>>(OnPlayerDetached);

        _overlay = new RMCHallucinationShadowEyesOverlay();
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlays.RemoveOverlay(_overlay);
    }

    private void OnApplied(Entity<RMCHallucinationShadowEyesComponent> ent, ref StatusEffectAppliedEvent args)
    {
        if (args.Target == _player.LocalEntity)
            Show(ent);
    }

    private void OnRemoved(Entity<RMCHallucinationShadowEyesComponent> ent, ref StatusEffectRemovedEvent args)
    {
        if (_overlay.Effect == ent.Owner)
            _overlay.Effect = null;
    }

    private void OnPlayerAttached(Entity<RMCHallucinationShadowEyesComponent> ent, ref StatusEffectRelayedEvent<LocalPlayerAttachedEvent> args)
    {
        Show(ent);
    }

    private void OnPlayerDetached(Entity<RMCHallucinationShadowEyesComponent> ent, ref StatusEffectRelayedEvent<LocalPlayerDetachedEvent> args)
    {
        _overlay.Reset();
        _overlays.RemoveOverlay(_overlay);
    }

    private void Show(EntityUid effect)
    {
        _overlay.Effect = effect;
        if (_overlays.HasOverlay<RMCHallucinationShadowEyesOverlay>())
            return;

        _overlay.Seed = _random.NextFloat(0, 100);
        _overlays.AddOverlay(_overlay);
    }
}
