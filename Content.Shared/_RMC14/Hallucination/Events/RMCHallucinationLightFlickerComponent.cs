using Robust.Shared.Audio;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationLightFlickerComponent : Component
{
    [DataField]
    public TimeSpan DurationMin = TimeSpan.FromSeconds(6);

    [DataField]
    public TimeSpan DurationMax = TimeSpan.FromSeconds(10);

    [DataField]
    public float Range = 9;

    [DataField]
    public TimeSpan OnMin = TimeSpan.FromSeconds(0.1);

    [DataField]
    public TimeSpan OnMax = TimeSpan.FromSeconds(0.6);

    [DataField]
    public TimeSpan OffMin = TimeSpan.FromSeconds(0.05);

    [DataField]
    public TimeSpan OffMax = TimeSpan.FromSeconds(0.2);

    [DataField]
    public float BrownoutDepth = 0.6f;

    [DataField]
    public float HissChance = 0.6f;

    [DataField]
    public float HissDistanceMin = 2;

    [DataField]
    public float HissDistanceMax = 4;

    [DataField]
    public SoundSpecifier HissSound = new SoundCollectionSpecifier("XenoHiss");
}
