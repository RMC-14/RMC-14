using Robust.Client.Graphics;

namespace Content.Client._RMC14.Xenonids.Targeting;

public sealed partial class XenoAbilityPreviewSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay.AddOverlay(new XenoAbilityPreviewOverlay(EntityManager));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        if (_overlay.TryGetOverlay<XenoAbilityPreviewOverlay>(out var overlay))
            overlay.ClearEffectSprites();

        _overlay.RemoveOverlay<XenoAbilityPreviewOverlay>();
    }
}
