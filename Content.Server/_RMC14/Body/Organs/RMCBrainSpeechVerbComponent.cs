using Content.Shared.Speech;
using Robust.Shared.Prototypes;

namespace Content.Server._RMC14.Body.Organs;

/// <summary>
///     on a mob once brain damage has changed their verb,
///     holds the verb for what they just said until they say something else
/// </summary>
[RegisterComponent]
[Access(typeof(RMCBrainSpeechSystem))]
public sealed partial class RMCBrainSpeechVerbComponent : Component
{
    [DataField]
    public ProtoId<SpeechVerbPrototype>? Verb;
}
