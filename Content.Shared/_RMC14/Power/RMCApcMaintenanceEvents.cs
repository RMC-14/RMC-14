namespace Content.Shared._RMC14.Power;

/// <summary>
/// Raised on the APC after a user successfully removes its power cell.
/// </summary>
[ByRefEvent]
public readonly record struct RMCApcCellRemovedEvent(EntityUid User);
