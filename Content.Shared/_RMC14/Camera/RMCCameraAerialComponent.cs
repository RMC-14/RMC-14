using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Camera;

/// <summary>
/// lets people adjust the aerial on a camera computer so it looks for every camera again
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedRMCCameraSystem))]
public sealed partial class RMCCameraAerialComponent : Component
{
    /// <summary>
    /// how long adjusting the aerial takes
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan Delay = TimeSpan.FromSeconds(5);
}
