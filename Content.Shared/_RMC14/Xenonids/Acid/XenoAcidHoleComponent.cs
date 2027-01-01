using Robust.Shared.GameStates;
using Robust.Shared.Maths;

namespace Content.Shared._RMC14.Xenonids.Acid;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(XenoAcidHoleSystem))]
public sealed partial class XenoAcidHoleComponent : Component
{
    [DataField]
    public TimeSpan CrawlDelay = TimeSpan.FromSeconds(1.5);

    [DataField]
    public TimeSpan BreakDelay = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan ThrowDelay = TimeSpan.FromSeconds(1);

    [DataField]
    public float ThrowSpeed = 5f;

    [DataField]
    public float ThrowMinDistance = 1f;

    [DataField]
    public float ThrowMaxDistance = 2f;

    [DataField]
    public Angle ThrowSpread = Angle.FromDegrees(45);

    [DataField]
    public int RepairMaterialCost = 3;

    [DataField]
    public int RepairNailCost = 12;

    [DataField]
    public float RepairHealFraction = 0.05f;

    [AutoNetworkedField]
    public EntityUid? Wall;

    [AutoNetworkedField]
    public Direction EntranceDirection = Direction.South;
}
