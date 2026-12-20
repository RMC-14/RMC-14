using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Chemistry.SpeedModifier;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCReagentSpeedModifierSystem))]
public sealed partial class RMCReagentSpeedModifierComponent : Component
{
    [DataField, AutoNetworkedField]
    public Dictionary<string, float> Delays = new();

    [DataField, AutoNetworkedField]
    public Dictionary<string, TimeSpan> ExpiresAt = new();

    [DataField, AutoNetworkedField]
    public TimeSpan Lifetime = TimeSpan.FromSeconds(2);

    [DataField, AutoNetworkedField]
    public float ReducibleFloor = 0.1f;
}
