using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeCasComponent : Component
{
    [DataField]
    public TimeSpan FirstShotDelay = TimeSpan.FromSeconds(1.5);

    [DataField]
    public TimeSpan ShotDelay = TimeSpan.FromSeconds(0.1);

    [DataField]
    public TimeSpan ImpactTime = TimeSpan.FromSeconds(0.5);

    [DataField]
    public int Shots = 10;

    [DataField]
    public int SoundEveryShots = 3;

    [DataField]
    public float Spread = 3;

    [DataField]
    public float TargetDistanceMin = 4;

    [DataField]
    public float TargetDistanceMax = 8;

    [DataField]
    public EntProtoId ImpactVisual = "RMCHallucinationCasImpact";

    [DataField]
    public SoundSpecifier FireSound = new SoundPathSpecifier("/Audio/_RMC14/Dropship/gau.ogg");

    [DataField]
    public SoundSpecifier ImpactSound = new SoundPathSpecifier("/Audio/_RMC14/Dropship/gauimpact.ogg", AudioParams.Default.WithVolume(-6));
}
