using Content.Shared._RMC14.Xenonids.Evolution;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.ManageHive.Boons;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(XenoEvolutionSystem))]
public sealed partial class HiveBoonAdaptabilityComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public Dictionary<int, List<EntProtoId>> Castes = new();
}
