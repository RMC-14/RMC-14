namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeRadioComponent : Component
{
    [DataField]
    public List<string> Lines = new()
    {
        "{0}, where are you?",
        "{0}! Behind you!",
        "Fall back! Fall back!",
        "Pull back to the FOB!",
        "Everyone fall back, now!",
        "{0}! Help me! They dragging me away!",
        "{0}, please! Im pinned down, I need you!",
        "This is on you, {0}. You got us killed.",
        "{0}... we're all dead because of you.",
        "{0}, Im sorry... please forgive me...",
        "Forgive me, {0}. I didn't mean to leave you.",
    };
}
