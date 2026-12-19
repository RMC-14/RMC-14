using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Body.Organs;

/// <summary>
///     keeps hurt organs from acting up, whatever causes it tops it up every tick it keeps going,
///     like a chem doing it for as long as its in the blood
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(RMCOrganSystem))]
public sealed partial class RMCOrganStasisComponent : Component
{
    /// <summary>
    ///     when it runs out unless it gets topped up
    /// </summary>
    [DataField, AutoNetworkedField, AutoPausedField]
    public TimeSpan EndsAt;
}
