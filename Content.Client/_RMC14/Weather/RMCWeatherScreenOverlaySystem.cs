using Content.Client.Weather;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._RMC14.Weather;

/// <summary>
///     Registers the local fullscreen weather obstruction overlay.
/// </summary>
public sealed partial class RMCWeatherScreenOverlaySystem : EntitySystem
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private IOverlayManager _overlay = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private WeatherSystem _weather = default!;

    public override void Initialize()
    {
        base.Initialize();
        // The overlay reads replicated weather cycle state and Robust weather alpha client-side.
        _overlay.AddOverlay(new RMCWeatherFullscreenOverlay(
            EntityManager,
            _player,
            _weather,
            _map,
            _transform,
            _lookup,
            _timing,
            _prototypes));
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlay.RemoveOverlay<RMCWeatherFullscreenOverlay>();
    }
}
