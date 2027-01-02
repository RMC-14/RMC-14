using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Intel;

[RegisterComponent, NetworkedComponent]
[Access(typeof(IntelSystem))]
public sealed partial class IntelVialBoxComponent : Component
{
    [DataField]
    public int SlotCount = 6;

    [DataField]
    public string VialSolution = "beaker";

    [DataField]
    public FixedPoint2 VialFillAmount = 30;

    [DataField]
    public float CatalystChance = 0.04f;
}
