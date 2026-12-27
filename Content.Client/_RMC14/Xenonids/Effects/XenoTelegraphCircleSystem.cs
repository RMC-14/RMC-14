using Robust.Client.Graphics;

namespace Content.Client._RMC14.Xenonids.Effects;

public sealed partial class XenoTelegraphCircleSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        _overlay.AddOverlay(new XenoTelegraphCircleOverlay(EntityManager));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlay.RemoveOverlay<XenoTelegraphCircleOverlay>();
    }
}
