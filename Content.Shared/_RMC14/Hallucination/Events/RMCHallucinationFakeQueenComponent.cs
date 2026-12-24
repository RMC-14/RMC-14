using Robust.Shared.Audio;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeQueenComponent : Component
{
    [DataField]
    public SoundSpecifier StepSound = new SoundCollectionSpecifier("XenoFootstepLarge");

    [DataField]
    public TimeSpan StepEvery = TimeSpan.FromSeconds(0.6);

    [DataField]
    public float StartDistance = 12;

    [DataField]
    public float ArriveDistance = 1;

    [DataField]
    public SoundSpecifier GrowlSound = new SoundCollectionSpecifier("XenoGrowl");
}
