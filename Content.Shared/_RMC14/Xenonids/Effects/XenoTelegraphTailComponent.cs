using Robust.Shared.Utility;

namespace Content.Shared._RMC14.Xenonids.Effects;

[RegisterComponent]
[Access(typeof(XenoEffectSystem))]
public sealed partial class XenoTelegraphTailComponent : Component
{
    [DataField(required: true)]
    public SpriteSpecifier.Rsi Segment = default!;

    [DataField(required: true)]
    public SpriteSpecifier.Rsi Tip = default!;

    [DataField]
    public Color? Tint;

    [DataField]
    public TimeSpan ExtendTime = TimeSpan.FromSeconds(0.09);

    [DataField]
    public float Length;
}
