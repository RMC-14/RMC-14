using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Intel;

[RegisterComponent, NetworkedComponent]
[Access(typeof(IntelSystem))]
public sealed partial class IntelResearchPaperComponent : Component
{
    [DataField]
    public float LegendaryWeight = 5f;

    [DataField]
    public float CipheringWeight = 3f;
}
