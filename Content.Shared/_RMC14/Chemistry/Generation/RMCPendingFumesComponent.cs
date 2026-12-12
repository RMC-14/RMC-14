using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Chemistry.Generation;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class RMCPendingFumesComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan ReleaseAt;

    [DataField]
    public EntityUid Solution;

    [DataField]
    public EntProtoId Smoke = "RMCSmokeChemical";

    [DataField]
    public float Duration = 10;

    [DataField]
    public int MinSize = 3;

    [DataField]
    public int MaxSize = 8;
}
