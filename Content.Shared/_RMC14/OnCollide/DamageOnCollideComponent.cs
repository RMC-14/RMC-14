using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Damage;
using Content.Shared.Physics;
using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.OnCollide;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedOnCollideSystem))]
public sealed partial class DamageOnCollideComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool InitDamaged;

    [DataField, AutoNetworkedField]
    public EntityUid? Chain;

    [DataField(required: true)]
    [Access(typeof(SharedOnCollideSystem), typeof(SharedRMCFlammableSystem))]
    public DamageSpecifier Damage = new();

    [DataField]
    public DamageSpecifier ChainDamage = new();

    [DataField]
    public DamageSpecifier? InitialHitDamageBonus = new();

    [DataField, AutoNetworkedField]
    public HashSet<EntityUid> Damaged = new();

    [DataField]
    public EntityWhitelist? Whitelist;

    [DataField]
    public bool DamageDead;

    [DataField]
    public ProtoId<EmotePrototype>? Emote = "Scream";

    [DataField]
    public ProtoId<EmotePrototype>? XenoEmote = "Hiss";

    [DataField]
    public bool Acidic = false;

    [DataField]
    public bool Fire = false;

    [DataField]
    public CollisionGroup Collision = CollisionGroup.FullTileLayer;

    [DataField]
    public int AcidComboMaxTier = 2;

    [DataField]
    public DamageSpecifier? AcidComboDamage;

    [DataField]
    public DamageSpecifier? AcidComboDamageChain;

    [DataField]
    public TimeSpan AcidComboParalyze;

    [DataField]
    public int DirectHitMultiplier = 3;

    [DataField]
    public TimeSpan Paralyze;

    [DataField]
    [Access(typeof(SharedOnCollideSystem), typeof(SharedRMCFlammableSystem))]
    public bool IgnoreResistances;

    [DataField]
    public int ArmorPenetration;

    [DataField]
    public bool CanRehit;

    [DataField, AutoNetworkedField]
    public bool Disabled = false;
}
