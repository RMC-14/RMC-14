using Content.Shared.Alert;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeHudComponent : Component
{
    [DataField]
    public List<RMCHallucinationFakeHudEntry> Huds = new()
    {
        new() { Threshold = "HumanCrit" },
        new() { Threshold = "HumanDead" },
        new() { Alert = "LowOxygen", Weight = 2, KeepWhileSuffocating = true },
        new() { Alert = "Toxins", Weight = 2 },
    };

    [DataField]
    public TimeSpan DurationMin = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan DurationMax = TimeSpan.FromSeconds(25);
}

[DataDefinition]
public sealed partial class RMCHallucinationFakeHudEntry
{
    [DataField]
    public ProtoId<AlertPrototype>? Threshold;

    [DataField]
    public ProtoId<AlertPrototype>? Alert;

    [DataField]
    public float Weight = 1;

    [DataField]
    public bool KeepWhileSuffocating;
}
