using Robust.Shared.GameStates;
using Robust.Shared.Player;

namespace Content.Shared._RMC14.Overwatch;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedOverwatchConsoleSystem))]
public sealed partial class OverwatchWatchingComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Watching;

    public EntityUid? Viewer;
    public ICommonSession? WatchingSession;
    public const float OffsetAmount = 10f; // 10f matches binoculars offset
    public const float ZoomAmount = 1.5f; // 1.5f matches binoculars zoom
}
