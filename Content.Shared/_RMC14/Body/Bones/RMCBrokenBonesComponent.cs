using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Body.Bones;

/// <summary>
///     on a mob while it has a broken bone without a splint so only those mobs get checked for dropping things and falling over,
///     only the server uses it so it isnt networked but it can be if the client ever needs it
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(RMCBonesSystem))]
public sealed partial class RMCBrokenBonesComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextEffects;
}
