using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Body.Organs;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCOrganSystem))]
public sealed partial class RMCBrainComponent : Component
{
    [DataField, AutoNetworkedField]
    public float WanderChance = 0.1f;

    [DataField, AutoNetworkedField]
    public float SeizureChance = 0.1f;

    [DataField, AutoNetworkedField]
    public TimeSpan SeizureTime = TimeSpan.FromSeconds(2);

    [DataField, AutoNetworkedField]
    public TimeSpan SeizureJitterTime = TimeSpan.FromSeconds(10);
}
