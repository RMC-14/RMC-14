using Content.Shared.FixedPoint;

// ReSharper disable CheckNamespace
namespace Content.Shared.Chemistry.Components;
// ReSharper restore CheckNamespace

public sealed partial class SmokeComponent
{
    [ViewVariables]
    public SmokeSpillBudget? SpillBudget;
}

public sealed class SmokeSpillBudget
{
    public FixedPoint2 Remaining;
}
