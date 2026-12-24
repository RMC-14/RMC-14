using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Chemistry.Addiction;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
[Access(typeof(RMCAddictionSystem))]
public sealed partial class RMCAddictedComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<RMCAddictionRecord> Addictions = new();

    [DataField, AutoNetworkedField]
    public float SpeedMultiplier = 1f;

    [DataField]
    public int MaxStage = 4;

    [DataField]
    public float ProgressionThreshold = 300f;

    [DataField]
    public float DecayPerTick = 0.383f;

    [DataField]
    public TimeSpan UpdateEvery = TimeSpan.FromSeconds(2);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;
}

[Serializable, DataDefinition]
public sealed partial class RMCAddictionRecord
{
    [DataField(required: true)]
    public string ReagentId = string.Empty;

    [DataField]
    public int Stage = 1;

    [DataField]
    public float AddictionProgression;

    [DataField]
    public float WithdrawalProgression;

    [DataField(required: true)]
    public float Multiplier;
}
