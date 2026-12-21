using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeParasiteComponent : Component
{
    [DataField]
    public float RunSpeed = 5;

    [DataField]
    public float LeapRange = 2;

    [DataField]
    public TimeSpan LeapDelay = TimeSpan.FromSeconds(0.5);

    [DataField]
    public TimeSpan LeapTime = TimeSpan.FromSeconds(0.35);

    [DataField]
    public TimeSpan GiveUp = TimeSpan.FromSeconds(8);

    [DataField]
    public TimeSpan Knockdown = TimeSpan.FromSeconds(4);

    [DataField]
    public TimeSpan FaceDuration = TimeSpan.FromSeconds(4);

    [DataField]
    public TimeSpan FaceFade = TimeSpan.FromSeconds(1.5);

    [DataField]
    public EntProtoId Visual = "RMCHallucinationParasite";

    [DataField]
    public EntProtoId FaceVisual = "RMCHallucinationParasiteFace";

    [DataField]
    public SoundSpecifier SkitterSound = new SoundCollectionSpecifier("XenoVentCrawl");
}
