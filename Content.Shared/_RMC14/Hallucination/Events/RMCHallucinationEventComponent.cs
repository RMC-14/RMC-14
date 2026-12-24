namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationEventComponent : Component
{
    [DataField]
    public string? CooldownGroup;
}
