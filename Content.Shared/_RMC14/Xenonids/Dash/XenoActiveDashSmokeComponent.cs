using Robust.Shared.Map;

namespace Content.Shared._RMC14.Xenonids.Dash;

[RegisterComponent]
[Access(typeof(XenoDashSmokeSystem))]
public sealed partial class XenoActiveDashSmokeComponent : Component
{
    [DataField]
    public EntityCoordinates Origin;
}
