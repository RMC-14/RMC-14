using Content.Shared.FixedPoint;

namespace Content.Shared._RMC14.Projectiles;

/// <summary>
///     raised on the target once a projectile has rolled to hit it
///     the shot hits if accuracy is still at least the roll after every handler
/// </summary>
[ByRefEvent]
public record struct RMCProjectileAccuracyRolledEvent(EntityUid Projectile, FixedPoint2 Accuracy, float Roll);
