using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Elevators;

/// <summary>
/// Overrides a spawned grid's elevator id with the current destination's id
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class RMCElevatorIdSpawnerOverrideComponent : Component;
