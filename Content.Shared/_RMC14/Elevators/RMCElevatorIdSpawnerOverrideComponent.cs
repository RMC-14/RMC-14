using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Elevators;

/// <summary>
/// Overrides a spawned grid's elevator id, and all the elevator panels in it with a matching elevator id get overwritten
/// For using the same map file for different networks
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RMCElevatorIdSpawnerOverrideComponent : Component
{
    [DataField, AutoNetworkedField]
    public string NewElevatorId = string.Empty;
}
