using Robust.Shared.Utility;

namespace Content.Shared._RMC14.Buckle;

[RegisterComponent]
public sealed partial class RMCStrapOverlayComponent : Component
{
    [DataField(required: true)]
    public SpriteSpecifier.Rsi Sprite = default!;
}
