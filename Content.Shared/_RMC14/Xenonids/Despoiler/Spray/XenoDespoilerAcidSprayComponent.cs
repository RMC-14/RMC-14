using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Spray;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class XenoDespoilerAcidSprayComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool EnhancesAcid;

    [DataField, AutoNetworkedField]
    public EntityUid? Caster;

    [DataField, AutoNetworkedField]
    public EntProtoId<XenoAcidTypeComponent> Acid = "RMCWeakLingeringAcid";
}
