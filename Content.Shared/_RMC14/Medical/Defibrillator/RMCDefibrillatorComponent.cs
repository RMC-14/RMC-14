// ReSharper disable CheckNamespace
namespace Content.Shared.Medical;
// ReSharper restore CheckNamespace

public sealed partial class DefibrillatorComponent
{
    [DataField]
    public int HeartDamageMin = 3;

    [DataField]
    public int HeartDamageMax = 5;

    [DataField]
    public float FailedHeartDamageChance = 0.25f;

    [DataField]
    public LocId BrokenHeartMessage = "rmc-defibrillator-heart-damage";
}
