namespace Content.Shared._RMC14.Medical.Surgery;

[RegisterComponent]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgerySurfaceProfileComponent : Component
{
    [DataField]
    public int FailurePenalty;

    [DataField]
    public float SpeedMultiplier = 1f;
}
