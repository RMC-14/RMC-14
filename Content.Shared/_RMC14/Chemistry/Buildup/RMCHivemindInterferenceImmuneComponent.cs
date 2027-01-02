using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Chemistry.Buildup;

[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(RMCHivemindInterferenceSystem))]
public sealed partial class RMCHivemindInterferenceImmuneComponent : Component
{
    [DataField]
    public float Remaining = 30f;

    [DataField]
    public float Max = 30f;

    [DataField]
    public float ReapplyExtension = 1f;

    [DataField]
    public TimeSpan UpdateEvery = TimeSpan.FromSeconds(1);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;
}
