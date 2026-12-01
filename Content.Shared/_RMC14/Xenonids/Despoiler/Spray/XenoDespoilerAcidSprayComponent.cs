using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Spray;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class XenoDespoilerAcidSprayComponent : Component
{
    [DataField, AutoNetworkedField]
    public bool EnhancesAcid;

    [DataField, AutoNetworkedField]
    public EntityUid? Caster;
}
