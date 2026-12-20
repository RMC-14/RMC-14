using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Chemistry.Buildup;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(RMCHivemindInterferenceSystem))]
public sealed partial class RMCHivemindInterferenceComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Magnitude;

    [DataField, AutoNetworkedField]
    public float DissipationRate = 1f;

    [DataField, AutoNetworkedField]
    public float MaxBuildup = 90f;

    [DataField]
    public TimeSpan UpdateEvery = TimeSpan.FromSeconds(1);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;
}
