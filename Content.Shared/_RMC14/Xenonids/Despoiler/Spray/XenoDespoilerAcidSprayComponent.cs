using Content.Shared.Damage;
using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Spray;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class XenoDespoilerAcidSprayComponent : Component
{
    [DataField(required: true)]
    public DamageSpecifier Damage = new();

    [DataField, AutoNetworkedField]
    public bool Stuns;

    [DataField, AutoNetworkedField]
    public bool EnhancesAcid;

    [DataField, AutoNetworkedField]
    public TimeSpan StunDuration = TimeSpan.FromSeconds(1);

    [DataField, AutoNetworkedField]
    public TimeSpan GrantImmunityDuration = TimeSpan.FromSeconds(3);

    [DataField, AutoNetworkedField]
    public EntityUid? Caster;
}
