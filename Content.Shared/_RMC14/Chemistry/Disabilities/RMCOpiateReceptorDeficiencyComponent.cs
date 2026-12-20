using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Chemistry.Disabilities;

// TODO RMC14: grant this from a character trait
[RegisterComponent, NetworkedComponent, Access(typeof(RMCDisabilityRejuvenateSystem))]
public sealed partial class RMCOpiateReceptorDeficiencyComponent : Component;
