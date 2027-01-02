namespace Content.Shared._RMC14.Xenonids.Effects;

[RegisterComponent]
[Access(typeof(XenoEffectSystem))]
public sealed partial class XenoEffectFadeComponent : Component
{
    [DataField]
    public TimeSpan FadeTime = TimeSpan.FromSeconds(0.12);

    [ViewVariables]
    public TimeSpan StartTime;

    [ViewVariables]
    public TimeSpan EndTime;
}
