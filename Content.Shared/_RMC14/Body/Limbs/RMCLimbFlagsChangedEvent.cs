using Content.Shared._RMC14.Body.Zones;

namespace Content.Shared._RMC14.Body.Limbs;

/// <summary>
///     raised on the mob when the flags on one of its limbs change like a bone breaking or a splint coming off,
///     only raised where the change happens so a client that just gets the new flags from the server never sees it
/// </summary>
[ByRefEvent]
public readonly record struct RMCLimbFlagsChangedEvent(RMCTargetZone Zone, RMCLimbFlags OldFlags, RMCLimbFlags NewFlags);
