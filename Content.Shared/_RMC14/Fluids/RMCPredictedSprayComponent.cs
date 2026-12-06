using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Fluids;

/// <summary>
///     makes your client predict the puff and sound when you spray this
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class RMCPredictedSprayComponent : Component;
