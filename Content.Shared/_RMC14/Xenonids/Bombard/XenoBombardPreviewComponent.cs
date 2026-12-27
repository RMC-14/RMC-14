using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Bombard;

[RegisterComponent]
[Access(typeof(XenoBombardSystem))]
public sealed partial class XenoBombardPreviewComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Perimeter;
}
