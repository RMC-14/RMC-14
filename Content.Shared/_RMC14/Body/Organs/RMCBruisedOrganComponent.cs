using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Body.Organs;

/// <summary>
///     on an organ while its bruised or broken so only those organs get checked
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(RMCOrganSystem))]
public sealed partial class RMCBruisedOrganComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextEffects;
}
