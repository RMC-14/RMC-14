using System.Numerics;

namespace Content.Shared._RMC14.Fluids;

/// <summary>
///     Raised on a sprayer after it has successfully sprayed.
/// </summary>
/// <param name="User">The entity that used the sprayer.</param>
/// <param name="Direction">The normalized world direction of the spray.</param>
/// <param name="HitUser">Whether the user was spraying themselves.</param>
[ByRefEvent]
public readonly record struct RMCSprayedEvent(EntityUid User, Vector2 Direction, bool HitUser);
