using Robust.Shared.Map;

namespace Content.Client._RMC14.Xenonids.Leap;

[RegisterComponent]
[Access(typeof(XenoAfterimageTrailSystem))]
public sealed partial class XenoAfterimageTrailComponent : Component
{
    [DataField]
    public EntityCoordinates LastTile;

    [DataField]
    public EntityCoordinates LastPosition;
}
