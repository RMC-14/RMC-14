using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Body.Organs;

/// <summary>
///     lets high toxin damage hurt the liver
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCOrganSystem))]
public sealed partial class RMCLiverToxinsComponent : Component
{
    [DataField, AutoNetworkedField]
    public ProtoId<DamageGroupPrototype> ToxinGroup = "Toxin";

    [DataField, AutoNetworkedField]
    public FixedPoint2 Threshold = 60;

    [DataField, AutoNetworkedField]
    public FixedPoint2 Damage = 2;

    [DataField, AutoNetworkedField]
    public TimeSpan DamageEvery = TimeSpan.FromSeconds(20);

    /// <summary>
    ///     none of it happens while this is in the blood
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<ReagentPrototype> AntiToxin = "CMDylovene";
}
