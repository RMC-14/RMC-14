using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Dash;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(XenoDashSmokeSystem))]
public sealed partial class XenoDashSmokeComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntProtoId Smoke = "RMCEffectXenoDashSmoke";

    [DataField, AutoNetworkedField]
    public EntProtoId SmokeLarge = "RMCEffectXenoDashSmokeLarge";

    [DataField, AutoNetworkedField]
    public int MinTier = 1;

    [DataField, AutoNetworkedField]
    public int MaxTier = 3;

    [DataField, AutoNetworkedField]
    public int LargeTier = 3;
}
