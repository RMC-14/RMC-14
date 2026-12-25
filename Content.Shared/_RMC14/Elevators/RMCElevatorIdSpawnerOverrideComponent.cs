using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Elevators;

/// <summary>
/// Overrides a spawned grid's elevator id
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RMCElevatorIdSpawnerOverrideComponent : Component
{
    [DataField, AutoNetworkedField]
    public string NewElevatorId = string.Empty;
}
