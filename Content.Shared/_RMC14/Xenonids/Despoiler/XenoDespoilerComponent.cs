using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared.Damage;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Xenonids.Despoiler;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class XenoDespoilerComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool NextAbilityEmpowered;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan? EmpowerExpiresAt;

    [DataField, AutoNetworkedField]
    public DamageSpecifier TailStabDamagePerAcidTier = new() { DamageDict = { ["Heat"] = 15 } };

    [DataField, AutoNetworkedField]
    public int APPerAcidTier = 10;

    [DataField, AutoNetworkedField]
    public EntProtoId<XenoAcidTypeComponent> Acid = "RMCWeakLingeringAcid";
}
