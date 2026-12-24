using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Chemistry.Generation;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCReactionIndicatorSystem))]
public sealed partial class RMCReactsUnsafelyComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool Sealed;
}
