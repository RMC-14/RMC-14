using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Ghost;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access()]
public sealed partial class RMCJoinGhostComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntProtoId ActionId = "RMCActionJoinGhost";

    [DataField, AutoNetworkedField]
    public EntityUid? Action;
}
