using Content.Shared.NPC.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Marines.Announce;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedMarineAnnounceSystem))]
public sealed partial class ReceiveAnnouncementsComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<ProtoId<NpcFactionPrototype>> Factions = new();
}
