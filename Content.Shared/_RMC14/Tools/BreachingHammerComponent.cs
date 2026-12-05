using Content.Shared.Construction.Prototypes;
using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Tools;

[RegisterComponent]
public sealed partial class BreachingHammerComponent : Component
{
    [DataField]
    public TimeSpan WallDoAfterTime = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan ReinforcedDoAfterTime = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan GirderDoAfterTime = TimeSpan.FromSeconds(3);

    [DataField]
    public ProtoId<ConstructionGraphPrototype> Graph = "CMGirder";

    [DataField]
    public string WallNode = "wall";

    [DataField]
    public string ReinforcedWallNode = "reinforcedWall";

    [DataField]
    public string GirderNode = "girder";

    [DataField]
    public EntProtoId WallResult = "CMGirder";

    [DataField]
    public EntProtoId ReinforcedWallResult = "CMGirderReinforced";

    [DataField]
    public EntProtoId GirderResult = "RMCGirderDamaged";

    [DataField]
    public EntityWhitelist? UserWhitelist;

    [DataField]
    public LocId StartPopup = "rmc-breaching-hammer-start";
}
