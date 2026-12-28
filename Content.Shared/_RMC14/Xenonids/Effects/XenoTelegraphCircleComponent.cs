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
    public float Thickness = 0.05f;

    [DataField]
    public float StartAlpha;

    [DataField]
    public Angle RotationSpeed;

    [DataField]
    public Angle RotationEndSpeed;

    [ViewVariables]
    public TimeSpan RotationEnd;

    [ViewVariables]
    public TimeSpan RotationDuration;
}
