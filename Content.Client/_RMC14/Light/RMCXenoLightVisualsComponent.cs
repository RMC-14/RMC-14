namespace Content.Client._RMC14.Light;

/// <summary>
/// a point light that looks different to xenos,
/// </summary>
[RegisterComponent]
[Access(typeof(RMCXenoLightVisualsSystem))]
public sealed partial class RMCXenoLightVisualsComponent : Component
{
    [DataField(required: true)]
    public float XenoEnergy;

    [DataField(required: true)]
    public float XenoRadius;

    [DataField]
    public float NormalEnergy;

    [DataField]
    public float NormalRadius;
}
