using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Vehicle;

[RegisterComponent]
public sealed partial class VehicleTrampleAttachmentComponent : Component
{
    [DataField]
    public float PercentBonus = 3f;
}

[RegisterComponent]
public sealed partial class VehicleSnowplowAttachmentComponent : Component
{
    [DataField]
    public int MinDamage = 7;

    [DataField]
    public int MaxDamage = 10;

    [DataField]
    public ProtoId<DamageTypePrototype> DamageType = "Blunt";

    [DataField]
    public float ThrowDistance = 1f;
}
