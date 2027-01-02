using Content.Shared.Chat.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeBodyComponent : Component
{
    [DataField]
    public int MaxBodies = 4;

    [DataField]
    public int SpawnMin = 1;

    [DataField]
    public int SpawnMax = 3;

    [DataField]
    public float CloneRange = 15;

    [DataField]
    public float MinDistance = 2;

    [DataField]
    public TimeSpan DurationMin = TimeSpan.FromSeconds(30);

    [DataField]
    public TimeSpan DurationMax = TimeSpan.FromSeconds(60);

    [DataField]
    public TimeSpan FirstSpeakMin = TimeSpan.FromSeconds(1);

    [DataField]
    public TimeSpan FirstSpeakMax = TimeSpan.FromSeconds(4);

    [DataField]
    public TimeSpan SpeakMin = TimeSpan.FromSeconds(4);

    [DataField]
    public TimeSpan SpeakMax = TimeSpan.FromSeconds(9);

    [DataField]
    public float BegChance = 0.6f;

    [DataField]
    public List<string> BegLines = new()
    {
        "Help... me...",
        "{0}... please... help me...",
        "Medic... someone... please...",
        "Don't... leave me here...",
        "I can't... feel my legs...",
        "Please... I dont want to die...",
        "{0}... why wont you help me...",
        "It hurts... it hurts so much...",
    };

    [DataField]
    public ProtoId<EmotePrototype> GaspEmote = "Gasp";

    [DataField]
    public RMCHallucinationRandomVisual Blood = RMCHallucinationRandomVisual.Blood();
}
