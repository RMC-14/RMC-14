namespace Content.Shared._RMC14.Body.Zones;

/// <summary>
///     a projectile that nearly missed the mob it was aimed at so it lands on a random limb instead of the aimed zone
///     only the server deals projectile damage so only the server adds this and it never needs networking
/// </summary>
[RegisterComponent]
[Access(typeof(RMCAimedAttackSystem))]
public sealed partial class RMCProjectileNearMissComponent : Component;
