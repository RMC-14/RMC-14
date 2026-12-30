using Content.Shared._RMC14.Xenonids.Despoiler.OozingWounds;
using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Xenonids.Spray;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(XenoSprayAcidSystem), typeof(XenoDespoilerOozingWoundsSystem))]
public sealed partial class XenoAcidSplatterComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Xeno;
}
