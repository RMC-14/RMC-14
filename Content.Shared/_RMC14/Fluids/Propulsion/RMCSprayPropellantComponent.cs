namespace Content.Shared._RMC14.Fluids.Propulsion;

/// <summary>
///     Spraying this while buckled to something with <see cref="RMCSprayPropellableComponent"/> propels it in the opposite direction.
/// </summary>
[RegisterComponent]
[Access(typeof(RMCSprayPropulsionSystem))]
public sealed partial class RMCSprayPropellantComponent : Component;
