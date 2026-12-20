using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Chemistry.Buildup;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(RMCSpeedBuildupSystem))]
public sealed partial class RMCSpeedBuildupComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Magnitude;

    [DataField, AutoNetworkedField]
    public float DissipationRate = 0.4f;

    [DataField, AutoNetworkedField]
    public float MaxBuildup = 10f;

    [DataField, AutoNetworkedField]
    public bool IncreaseSpeed;

    [DataField, AutoNetworkedField]
    public float SlowFactor = 0.075f;

    [DataField, AutoNetworkedField]
    public float BoostFactor = 0.1f;

    // cm13 HUMAN_STAMINA_MULTIPLIER
    [DataField]
    public float StaminaMultiplier = 5f;

    [DataField]
    public TimeSpan UpdateEvery = TimeSpan.FromSeconds(1);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;
}
