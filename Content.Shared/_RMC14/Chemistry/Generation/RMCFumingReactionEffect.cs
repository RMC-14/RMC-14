using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Chemistry.Generation;

public sealed partial class RMCFumingReactionEffect : RMCReactionIndicatorEffect<RMCFumingReactionEffect>
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(4);

    [DataField]
    public EntProtoId Smoke = "RMCSmokeChemical";

    [DataField]
    public float Duration = 10;

    [DataField]
    public int MinSize = 3;

    [DataField]
    public int MaxSize = 8;

    [DataField]
    public float SizeToRadius = 0.3f;

    [DataField]
    public SoundSpecifier? WarningSound = new SoundPathSpecifier("/Audio/Items/hiss.ogg");

    [DataField]
    public SoundSpecifier? BubblesSound = new SoundPathSpecifier("/Audio/Effects/Chemistry/bubbles.ogg");

    [DataField]
    public SoundSpecifier? ReleaseSound = new SoundPathSpecifier("/Audio/Effects/smoke.ogg");
}
