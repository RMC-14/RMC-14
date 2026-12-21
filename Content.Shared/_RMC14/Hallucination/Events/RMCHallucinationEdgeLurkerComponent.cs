using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationEdgeLurkerComponent : Component
{
    [DataField]
    public EntProtoId Visual = "RMCHallucinationLurker";

    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(20);

    [DataField]
    public float EdgeMargin = 1.5f;

    [DataField]
    public float VanishRange = 4;

    [DataField]
    public float HoverRange = 0.75f;

    [DataField]
    public TimeSpan Fade = TimeSpan.FromSeconds(0.3);
}
