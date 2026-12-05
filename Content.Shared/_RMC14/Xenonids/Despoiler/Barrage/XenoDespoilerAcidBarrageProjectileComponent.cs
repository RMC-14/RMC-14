using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared.Damage;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using System.Numerics;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Barrage;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class XenoDespoilerAcidBarrageProjectileComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntProtoId<XenoAcidTypeComponent> Acid = "RMCWeakLingeringAcid";

    [DataField, AutoNetworkedField]
    public TimeSpan AcidMultiplier = TimeSpan.FromSeconds(10);

    [DataField, AutoNetworkedField]
    public EntProtoId LingeringAcidProto = "RMCEffectDespoilerLingeringAcid";

    [DataField, AutoNetworkedField]
    public Vector2 Scale = Vector2.One;

    [DataField, AutoNetworkedField]
    public bool HitMob = false;

    [DataField, AutoNetworkedField]
    public DamageSpecifier BarricadeDamage = new() { DamageDict = { ["Heat"] = 4 } };

    [DataField, AutoNetworkedField]
    public DamageSpecifier ApplyBarricadeDamage = new() { DamageDict = { ["Heat"] = 25 } };

    [DataField, AutoNetworkedField]
    public TimeSpan BarricadeDuration = TimeSpan.FromSeconds(20);
}
