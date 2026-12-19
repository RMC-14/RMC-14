using Content.Shared._RMC14.Body.Zones;

namespace Content.Shared._RMC14.Body.Bones;

/// <summary>
///     raised on the mob when the bone in one of its limbs is about to roll to break so things like chems can change the chance,
///     the chance goes from 0 to 1 and 0 means the bone never breaks
/// </summary>
[ByRefEvent]
public record struct RMCBoneBreakChanceEvent(RMCTargetZone Zone, float Chance);
