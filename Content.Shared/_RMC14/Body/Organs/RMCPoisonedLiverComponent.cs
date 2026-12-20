using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Body.Organs;

/// <summary>
///     on a mob while its toxin damage is high enough to hurt its liver so only those mobs get checked
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(RMCOrganSystem))]
public sealed partial class RMCPoisonedLiverComponent : Component
{
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextDamage;
}
