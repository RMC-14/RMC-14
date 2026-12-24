namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationCallNameComponent : Component
{
    [DataField]
    public List<string> Lines = new()
    {
        "Hey, {0}!",
        "{0}, over here!",
        "{0}! Get over here, now!",
        "{0}, where are you?",
        "{0}... come here...",
        "{0}, I need help!",
    };
}
