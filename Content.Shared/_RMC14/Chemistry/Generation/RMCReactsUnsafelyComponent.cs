using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Chemistry.Generation;

[RegisterComponent, NetworkedComponent]
public sealed partial class RMCReactsUnsafelyComponent : Component
{
    [DataField]
    public bool Sealed;
}
