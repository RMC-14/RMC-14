using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Fluids.Propulsion;

/// <summary>
///     spray this while sat on a <see cref="RMCSprayPropellableComponent"/> and it flies the other way
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(RMCSprayPropulsionSystem))]
public sealed partial class RMCSprayPropellantComponent : Component;
