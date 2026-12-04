using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Medical.Surgery.Tools;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolQualityComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public float SpeedMultiplier;

    [DataField(required: true), AutoNetworkedField]
    public int FailurePenalty;
}
