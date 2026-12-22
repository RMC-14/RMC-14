using Content.Shared.Damage.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Body.Organs;

/// <summary>
///     poisons the body while its bruised or broken,
///     more the more hurt it is
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCOrganSystem))]
public sealed partial class RMCPoisoningOrganComponent : Component
{
    [DataField, AutoNetworkedField]
    public ProtoId<DamageTypePrototype> PoisonType = "Poison";

    [DataField, AutoNetworkedField]
    public float BruisedChance = 0.25f;

    [DataField, AutoNetworkedField]
    public float BruisedPoisonPerDamage = 0.1f / 3;

    [DataField, AutoNetworkedField]
    public float BrokenChance = 0.5f;

    [DataField, AutoNetworkedField]
    public float BrokenPoisonPerDamage = 0.2f / 3;
}
