using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Stab;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(XenoDespoilerFinishingStabSystem))]
public sealed partial class XenoDespoilerAcidTierComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Tier = 1;

    [DataField, AutoNetworkedField]
    public int MaxTier = 4;
}
