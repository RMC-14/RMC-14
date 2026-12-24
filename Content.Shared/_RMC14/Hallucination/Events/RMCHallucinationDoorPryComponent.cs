using Robust.Shared.Audio;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationDoorPryComponent : Component
{
    [DataField]
    public float MinDistance = 2;

    [DataField]
    public SoundSpecifier PrySound = new SoundCollectionSpecifier("XenoPry");

    [DataField]
    public SoundSpecifier HissSound = new SoundCollectionSpecifier("XenoHiss");

    [DataField]
    public TimeSpan SecondPryMin = TimeSpan.FromSeconds(1);

    [DataField]
    public TimeSpan SecondPryMax = TimeSpan.FromSeconds(1.5);

    [DataField]
    public TimeSpan HissMin = TimeSpan.FromSeconds(2.5);

    [DataField]
    public TimeSpan HissMax = TimeSpan.FromSeconds(3.5);
}
