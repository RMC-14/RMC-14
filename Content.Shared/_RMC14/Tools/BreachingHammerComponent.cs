using Content.Shared.Construction.Prototypes;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;
using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Tools;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class BreachingHammerComponent : Component
{
    [DataField, AutoNetworkedField]
    public TimeSpan WallDoAfterTime = TimeSpan.FromSeconds(5);

    [DataField, AutoNetworkedField]
    public TimeSpan ReinforcedDoAfterTime = TimeSpan.FromSeconds(10);

    [DataField, AutoNetworkedField ]
    public TimeSpan GirderDoAfterTime = TimeSpan.FromSeconds(3);

    [DataField, AutoNetworkedField ]
    public ProtoId<ConstructionGraphPrototype> Graph = "CMGirder";

    [DataField, AutoNetworkedField ]
    public string WallNode = "wall";

    [DataField, AutoNetworkedField ]
    public string ReinforcedWallNode = "reinforcedWall";

    [DataField, AutoNetworkedField ]
    public string GirderNode = "girder";

    [DataField, AutoNetworkedField ]
    public EntProtoId WallResult = "CMGirder";

    [DataField, AutoNetworkedField ]
    public EntProtoId ReinforcedWallResult = "CMGirderReinforced";

    [DataField, AutoNetworkedField ]
    public EntProtoId GirderResult = "RMCGirderDamaged";

    [DataField, AutoNetworkedField ]
    public EntityWhitelist? UserWhitelist;

    [DataField, AutoNetworkedField ]
    public LocId StartPopup = "rmc-breaching-hammer-start";
}
