using Robust.Shared.Audio;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeMortarComponent : Component
{
    [DataField]
    public TimeSpan ImpactWarnDelay = TimeSpan.FromSeconds(2.5);

    [DataField]
    public TimeSpan ImpactDelay = TimeSpan.FromSeconds(4.5);

    [DataField]
    public int ShellsMin = 1;

    [DataField]
    public int ShellsMax = 3;

    [DataField]
    public TimeSpan ShellIntervalMin = TimeSpan.FromSeconds(1);

    [DataField]
    public TimeSpan ShellIntervalMax = TimeSpan.FromSeconds(2);

    [DataField]
    public float TargetDistanceMin = 3;

    [DataField]
    public float TargetDistanceMax = 8;

    [DataField]
    public SoundSpecifier TravelSound = new SoundPathSpecifier("/Audio/_RMC14/Weapons/gun_mortar_travel.ogg");

    [DataField]
    public SoundSpecifier ExplosionSound = new SoundCollectionSpecifier("CMExplosion", AudioParams.Default.WithVolume(-3));

    [DataField]
    public List<RMCHallucinationVisual> Explosion = RMCHallucinationDefaults.Explosion();
}
