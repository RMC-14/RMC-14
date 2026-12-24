using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Chemistry.Generation;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(RMCExothermicReactionSystem))]
public sealed partial class RMCPendingCombustionComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan ReleaseAt;

    [DataField, AutoNetworkedField]
    public EntityCoordinates Coordinates;

    [DataField, AutoNetworkedField]
    public int Radius;

    [DataField, AutoNetworkedField]
    public int Intensity;

    [DataField, AutoNetworkedField]
    public int Duration;

    [DataField, AutoNetworkedField]
    public Color Color;

    [DataField, AutoNetworkedField]
    public SoundSpecifier? Sound;
}
