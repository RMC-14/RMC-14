using Content.Shared.Chat.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Body.Organs;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCOrganSystem))]
public sealed partial class RMCLungsComponent : Component
{
    [DataField, AutoNetworkedField]
    public float CoughBloodChance = 0.02f;

    [DataField, AutoNetworkedField]
    public FixedPoint2 CoughBloodLoss = 10;

    [DataField, AutoNetworkedField]
    public ProtoId<EmotePrototype> CoughBloodEmote = "RMCCoughBlood";

    [DataField, AutoNetworkedField]
    public float GaspChance = 0.04f;

    [DataField, AutoNetworkedField]
    public int LostBreaths = 15;

    [DataField, AutoNetworkedField]
    public ProtoId<EmotePrototype> GaspEmote = "RMCGaspForAir";
}
