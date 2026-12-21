namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationMotionBlipsComponent : Component
{
    [DataField]
    public TimeSpan DurationMin = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan DurationMax = TimeSpan.FromSeconds(20);

    [DataField]
    public int CountMin = 1;

    [DataField]
    public int CountMax = 4;

    [DataField]
    public float DistanceMin = 4;

    [DataField]
    public float DistanceMax = 7;

    [DataField]
    public float Step = 0.75f;
}
