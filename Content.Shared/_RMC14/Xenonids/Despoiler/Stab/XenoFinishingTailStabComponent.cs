using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared.Damage;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Despoiler;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class XenoFinishingTailStabComponent : Component
{

    [DataField, AutoNetworkedField]
    public DamageSpecifier TailStabDamagePerAcidTier = new() { DamageDict = { ["Heat"] = 15 } };

    [DataField, AutoNetworkedField]
    public int APPerAcidTier = 10;
}
