using Content.Shared.Chat.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeChestburstComponent : Component
{
    [DataField]
    public float ScreamerRange = 15;

    [DataField]
    public float DistanceMin = 6;

    [DataField]
    public float DistanceMax = 9;

    [DataField]
    public TimeSpan BurstMin = TimeSpan.FromSeconds(1.5);

    [DataField]
    public TimeSpan BurstMax = TimeSpan.FromSeconds(2.5);

    [DataField]
    public ProtoId<EmotePrototype> ScreamEmote = "Scream";

    [DataField]
    public SoundSpecifier BurstSound = new SoundCollectionSpecifier("XenoChestBurst");
}
