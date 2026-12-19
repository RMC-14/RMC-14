namespace Content.Shared._RMC14.Body.Organs;

/// <summary>
///     raised on the body when one of its organs gets more or less hurt enough to change its status
/// </summary>
[ByRefEvent]
public readonly record struct RMCOrganStatusChangedEvent(EntityUid Organ, RMCOrganStatus Old, RMCOrganStatus New);
