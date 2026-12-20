using Content.Shared._RMC14.Weapons.Ranged.IFF;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.IffTag;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCXenoIffTagSystem))]
public sealed partial class RMCXenoIffTagComponent : Component
{
    [DataField, AutoNetworkedField]
    public HashSet<EntProtoId<IFFFactionComponent>> Factions = new();

    [DataField, AutoNetworkedField]
    public TimeSpan RemoveDelay = TimeSpan.FromSeconds(5);

    [DataField, AutoNetworkedField]
    public TimeSpan ReprogramDelay = TimeSpan.FromSeconds(5);
}
