using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;

// ReSharper disable CheckNamespace
namespace Content.Shared.Body.Components;
// ReSharper restore CheckNamespace

public sealed partial class BloodstreamComponent
{
    // how far above BloodMaxVolume the blood solution can be filled
    [DataField, AutoNetworkedField]
    public FixedPoint2 BloodOverfillVolume = FixedPoint2.Zero;

    // hunger spent per unit of blood regenerated, regen stops without it
    [DataField, AutoNetworkedField]
    public float BloodRegenHungerCost;
}
