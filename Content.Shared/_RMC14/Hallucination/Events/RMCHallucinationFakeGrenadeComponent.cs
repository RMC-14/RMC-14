using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeGrenadeComponent : Component
{
    [DataField]
    public TimeSpan ThrowTime = TimeSpan.FromSeconds(0.4);

    [DataField]
    public TimeSpan Fuse = TimeSpan.FromSeconds(4);

    [DataField]
    public float ThrowDistance = 3;

    [DataField]
    public float SpinSpeed = 15;

    [DataField]
    public EntProtoId Visual = "RMCHallucinationGrenade";

    [DataField]
    public SoundSpecifier PrimeSound = new SoundPathSpecifier("/Audio/_RMC14/Explosion/armbomb.ogg");

    [DataField]
    public SoundSpecifier ExplosionSound = new SoundCollectionSpecifier("CMExplosion", AudioParams.Default.WithVolume(-3));

    [DataField]
    public List<RMCHallucinationVisual> Explosion = RMCHallucinationDefaults.Explosion();
}
