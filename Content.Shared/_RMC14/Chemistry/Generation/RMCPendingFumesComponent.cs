using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Chemistry.Generation;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(RMCFumingReactionSystem))]
public sealed partial class RMCPendingFumesComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan ReleaseAt;

    [DataField, AutoNetworkedField]
    public EntityUid Solution;

    [DataField, AutoNetworkedField]
    public EntProtoId Smoke = "RMCSmokeChemical";

    [DataField, AutoNetworkedField]
    public float Duration = 10;

    [DataField, AutoNetworkedField]
    public int MinSize = 3;

    [DataField, AutoNetworkedField]
    public int MaxSize = 8;

    [DataField, AutoNetworkedField]
    public float SizeToRadius = 0.3f;

    [DataField, AutoNetworkedField]
    public SoundSpecifier? BubblesSound;

    [DataField, AutoNetworkedField]
    public SoundSpecifier? ReleaseSound;
}
