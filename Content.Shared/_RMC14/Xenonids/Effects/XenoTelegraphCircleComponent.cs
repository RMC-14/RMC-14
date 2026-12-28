namespace Content.Shared._RMC14.Xenonids.Effects;

[RegisterComponent]
[Access(typeof(XenoEffectSystem))]
public sealed partial class XenoTelegraphCircleComponent : Component
{
    [DataField]
    public Color Color = Color.White;

    [DataField]
    public float Radius;

    [DataField]
    public Angle RotationSpeed;

    [ViewVariables]
    public TimeSpan RotationEnd;
}
