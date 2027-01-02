using Robust.Client.Graphics;

namespace Content.Client._RMC14.Weather;

/// <summary>
///     Registers the local fullscreen weather obstruction overlay.
/// </summary>
public sealed partial class RMCWeatherScreenOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();
        // The overlay reads replicated weather cycle state and Robust weather alpha client-side.
        _overlay.AddOverlay(new RMCWeatherFullscreenOverlay());
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlay.RemoveOverlay<RMCWeatherFullscreenOverlay>();
    }
}
