using Robust.Shared.GameStates;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.TacticalMap;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedTacticalMapSystem))]
public sealed partial class TacticalMapIconComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public SpriteSpecifier.Rsi? Icon;

    [DataField, AutoNetworkedField]
    public SpriteSpecifier.Rsi? Background;

    [DataField, AutoNetworkedField]
    public float Opacity = 1f;

    // higher draws on top of lower
    [DataField, AutoNetworkedField]
    public int DrawPriority;
}
