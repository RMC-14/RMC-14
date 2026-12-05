using Content.Shared.FixedPoint;

namespace Content.Shared._RMC14.Projectiles;

/// <summary>
///     raised on the target once a projectile has rolled to hit it
///     the shot hits if accuracy is still at least the roll after every handler
///     already hit means it hits no matter the roll like a hit the shooters client reported so the roll only decides where it lands
/// </summary>
[ByRefEvent]
public record struct RMCProjectileAccuracyRolledEvent(EntityUid Projectile, FixedPoint2 Accuracy, float Roll, bool AlreadyHit = false);
