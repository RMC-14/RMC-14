namespace Content.Shared._RMC14.Body.Zones;

/// <summary>
///     a projectile like a xeno spit that lands on any limb but the one its shooter is aiming at
///     in a volley only the first projectile does and the rest go for the chest
///     not networked on purpose since it only ever comes from the prototype so clients already have it
///     add NetworkedComponent if something ever adds it in code
/// </summary>
[RegisterComponent]
[Access(typeof(RMCAimedAttackSystem))]
public sealed partial class RMCProjectileScrambledZoneComponent : Component;
