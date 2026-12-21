using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Body.Organs;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCOrganSystem))]
public sealed partial class RMCBrainComponent : Component
{
    [DataField, AutoNetworkedField]
    public float WanderChance = 0.1f;

    /// <summary>
    ///     the same small nudge as the neurotoxin stumble,
    ///     a whole tile would slam them into walls and people
    /// </summary>
    [DataField, AutoNetworkedField]
    public float WanderDistance = 0.1f;

    [DataField, AutoNetworkedField]
    public float WanderSpeed = 10;

    [DataField, AutoNetworkedField]
    public float SeizureChance = 0.1f;

    [DataField, AutoNetworkedField]
    public TimeSpan SeizureTime = TimeSpan.FromSeconds(2);

    [DataField, AutoNetworkedField]
    public TimeSpan SeizureJitterTime = TimeSpan.FromSeconds(10);
}
