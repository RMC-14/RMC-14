using Robust.Shared.Audio;

namespace Content.Shared._RMC14.Chemistry.Generation;

public sealed partial class RMCEndothermicReactionEffect : RMCReactionIndicatorEffect<RMCEndothermicReactionEffect>
{
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(1);

    [DataField]
    public int Batches = 2;

    [DataField]
    public float BubblesChance = 0.1f;

    [DataField]
    public SoundSpecifier? BubblesSound = new SoundPathSpecifier("/Audio/Effects/Chemistry/bubbles.ogg");

    [DataField]
    public float ColdChance = 0.15f;

    [DataField]
    public float ColdRange = 0.5f;
}
