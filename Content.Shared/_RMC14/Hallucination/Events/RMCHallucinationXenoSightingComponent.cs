namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationXenoSightingComponent : Component
{
    [DataField]
    public int MinTiles = 3;

    [DataField]
    public int MaxTiles = 10;

    [DataField]
    public float MinDistance = 4;

    [DataField]
    public List<RMCHallucinationMovingXeno> Xenos = new()
    {
        new("RMCHallucinationRunner", 6),
        new("RMCHallucinationDrone", 4),
        new("RMCHallucinationLurker", 5),
    };
}
