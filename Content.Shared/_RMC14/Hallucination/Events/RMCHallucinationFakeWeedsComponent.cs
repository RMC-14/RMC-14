using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeWeedsComponent : Component
{
    [DataField]
    public EntProtoId NodePrototype = "XenoWeedsSource";

    [DataField]
    public EntProtoId WeedsPrototype = "XenoWeeds";

    [DataField]
    public SoundSpecifier PlantSound = new SoundCollectionSpecifier("RMCResinBuild", AudioParams.Default.WithVolume(-10f));

    [DataField]
    public float MinDistance = 2;

    [DataField]
    public TimeSpan Linger = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan Fade = TimeSpan.FromSeconds(3);
}
