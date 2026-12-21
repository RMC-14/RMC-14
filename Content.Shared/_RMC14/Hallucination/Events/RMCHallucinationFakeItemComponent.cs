using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeItemComponent : Component
{
    [DataField]
    public List<EntProtoId> Items = new()
    {
        "RMCHallucinationItemRevolver",
        "RMCHallucinationItemC4",
        "RMCHallucinationItemSword",
        "RMCHallucinationItemStunBaton",
        "RMCHallucinationItemEmag",
        "RMCHallucinationItemFlashbang",
    };

    [DataField]
    public List<string> Slots = new() { "belt", "pocket1", "pocket2" };

    [DataField]
    public TimeSpan DurationMin = TimeSpan.FromSeconds(1);

    [DataField]
    public TimeSpan DurationMax = TimeSpan.FromSeconds(5);
}
