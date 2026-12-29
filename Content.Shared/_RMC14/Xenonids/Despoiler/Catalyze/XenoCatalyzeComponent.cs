using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Catalyze;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]

public sealed partial class XenoCatalyzeComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool NextAbilityEmpowered;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan? EmpowerExpiresAt;
}
