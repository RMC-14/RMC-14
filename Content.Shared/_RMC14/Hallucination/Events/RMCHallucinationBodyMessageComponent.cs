namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationBodyMessageComponent : Component
{
    [DataField]
    public List<string> Lines = new()
    {
        "You feel a sharp pain in your chest.",
        "Something is crawling on you.",
        "You feel something moving under your skin.",
        "Your heart is racing.",
        "You hear breathing right behind you.",
        "You feel like you're being watched.",
        "Your vision swims for a moment.",
        "Something brushes against your leg.",
    };
}
