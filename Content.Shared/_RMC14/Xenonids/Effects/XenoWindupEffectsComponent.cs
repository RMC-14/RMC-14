using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Effects;

[RegisterComponent]
[Access(typeof(XenoEffectSystem))]
public sealed partial class XenoWindupEffectsComponent : Component
{
    [DataField]
    public List<EntityUid> Effects = new();

    [ViewVariables]
    public GameTick StartTick;
}
