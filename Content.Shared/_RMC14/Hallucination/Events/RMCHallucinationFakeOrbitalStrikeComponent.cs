using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeOrbitalStrikeComponent : Component
{
    [DataField]
    public TimeSpan AlertDelay = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan TravelDelay = TimeSpan.FromSeconds(12);

    [DataField]
    public TimeSpan WarnTwoDelay = TimeSpan.FromSeconds(16);

    [DataField]
    public TimeSpan WarnThreeDelay = TimeSpan.FromSeconds(20);

    [DataField]
    public TimeSpan ImpactDelay = TimeSpan.FromSeconds(24);

    [DataField]
    public TimeSpan CooldownPadding = TimeSpan.FromSeconds(2);

    [DataField]
    public int Blasts = 5;

    [DataField]
    public TimeSpan BlastInterval = TimeSpan.FromSeconds(0.15);

    [DataField]
    public float BlastSpreadMin = 1.5f;

    [DataField]
    public float BlastSpreadMax = 3;

    [DataField]
    public float TargetDistanceMin = 4;

    [DataField]
    public float TargetDistanceMax = 10;

    [DataField]
    public List<EntProtoId> Warheads = new()
    {
        "RMCOrbitalCannonWarheadExplosive",
        "RMCOrbitalCannonWarheadIncendiary",
        "RMCOrbitalCannonWarheadCluster",
    };

    [DataField]
    public SoundSpecifier AlertSound = new SoundPathSpecifier("/Audio/_RMC14/Effects/ob_alert.ogg");

    [DataField]
    public SoundSpecifier TravelSound = new SoundPathSpecifier("/Audio/_RMC14/Weapons/gun_orbital_travel.ogg", AudioParams.Default.WithMaxDistance(75));

    [DataField]
    public SoundSpecifier ExplosionSound = new SoundCollectionSpecifier("RMCExplosionBig");

    [DataField]
    public List<RMCHallucinationVisual> Explosion = RMCHallucinationDefaults.Explosion();
}
