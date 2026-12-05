namespace Content.Shared._RMC14.Body.Zones;

/// <summary>
///     a projectile that nearly missed the mob it was aimed at so it lands on a random limb instead of the aimed zone
///     not networked on purpose since only the server deals projectile damage and reads this
///     add NetworkedComponent if the client ever needs it
/// </summary>
[RegisterComponent]
[Access(typeof(RMCAimedAttackSystem))]
public sealed partial class RMCProjectileNearMissComponent : Component;
