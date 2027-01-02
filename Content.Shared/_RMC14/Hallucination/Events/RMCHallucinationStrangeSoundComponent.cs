using Robust.Shared.Audio;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationStrangeSoundComponent : Component
{
    [DataField]
    public List<RMCHallucinationSound> Sounds = new()
    {
        new(new SoundCollectionSpecifier("RMCHallucinationExplosion")),
        new(new SoundPathSpecifier("/Audio/_RMC14/Hallucinations/Glassbr1.ogg")),
        new(new SoundPathSpecifier("/Audio/_RMC14/Hallucinations/Glassbr2.ogg")),
        new(new SoundPathSpecifier("/Audio/_RMC14/Hallucinations/Glassbr3.ogg")),
        new(new SoundPathSpecifier("/Audio/_RMC14/Hallucinations/twobeep.ogg")),
        new(new SoundPathSpecifier("/Audio/_RMC14/Weapons/Guns/Gunshots/Gunshot.ogg"), true),
        new(new SoundCollectionSpecifier("RMCHallucinationCreepy")),
    };

    [DataField]
    public float DistanceMin = 3;

    [DataField]
    public float DistanceMax = 7;

    [DataField]
    public TimeSpan SecondSoundMin = TimeSpan.FromSeconds(1);

    [DataField]
    public TimeSpan SecondSoundMax = TimeSpan.FromSeconds(3);
}
