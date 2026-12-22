using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Body.Bones;

/// <summary>
///     on a mob while it has a broken bone without a splint so only those mobs get checked
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(RMCBonesSystem))]
public sealed partial class RMCBrokenBonesComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextEffects;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan LastMoved;
}
