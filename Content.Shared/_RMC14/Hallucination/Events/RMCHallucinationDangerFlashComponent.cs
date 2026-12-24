using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationDangerFlashComponent : Component
{
    [DataField]
    public TimeSpan DurationMin = TimeSpan.FromSeconds(8);

    [DataField]
    public TimeSpan DurationMax = TimeSpan.FromSeconds(15);

    [DataField]
    public EntProtoId C4Visual = "RMCHallucinationC4";

    [DataField]
    public EntProtoId FireVisual = "RMCHallucinationFire";

    [DataField]
    public float C4Chance = 0.5f;

    [DataField]
    public SoundSpecifier C4BeepSound = new SoundPathSpecifier("/Audio/Effects/beep1.ogg");

    [DataField]
    public TimeSpan C4BeepEvery = TimeSpan.FromSeconds(1);
}
