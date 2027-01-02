using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Projectile;

[RegisterComponent]
public sealed partial class XenoProjectileBurstPreviewComponent : Component
{
    [DataField(required: true)]
    public EntProtoId Projectile;

    [DataField]
    public Angle Spread = Angle.FromDegrees(360);

    [DataField]
    public float Speed = 20;

    [DataField]
    public bool DirectHit;
}
