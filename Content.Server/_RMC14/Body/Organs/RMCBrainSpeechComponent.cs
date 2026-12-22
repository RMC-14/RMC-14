using Content.Server.Speech.Prototypes;
using Content.Shared.Dataset;
using Content.Shared.FixedPoint;
using Content.Shared.Speech;
using Robust.Shared.Prototypes;

namespace Content.Server._RMC14.Body.Organs;

/// <summary>
///     from min damage everything said gets one of the effects,
///     picked by its weight against the others,
///     and when it would change nothing another one is picked
/// </summary>
[RegisterComponent]
[Access(typeof(RMCBrainSpeechSystem))]
public sealed partial class RMCBrainSpeechComponent : Component
{
    /// <summary>
    ///     starts when the brain breaks so it comes in with the seizures instead of after them
    /// </summary>
    [DataField]
    public FixedPoint2 MinDamage = 30;

    [DataField]
    public Dictionary<RMCBrainSpeechEffect, float> Effects = new()
    {
        [RMCBrainSpeechEffect.Stutter] = 1,
        [RMCBrainSpeechEffect.Phrase] = 1,
        [RMCBrainSpeechEffect.LetterSwap] = 1,
        [RMCBrainSpeechEffect.Accent] = 1,
    };

    /// <summary>
    ///     one word always stutters and the rest each have this chance to
    /// </summary>
    [DataField]
    public float StutterWordChance = 0.3f;

    [DataField]
    public ProtoId<SpeechVerbPrototype> StutterVerb = "RMCStammer";

    [DataField]
    public ProtoId<LocalizedDatasetPrototype>? Phrases;

    [DataField]
    public Dictionary<char, char> LetterSwaps = new();

    [DataField]
    public List<ProtoId<ReplacementAccentPrototype>> Accents = new();
}
