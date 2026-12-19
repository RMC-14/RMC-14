namespace Content.Shared._RMC14.Body.Zones;

/// <summary>
///     where a projectile lands on the mob it was fired at, saved when it gets fired so changing zone mid flight does nothing,
///     projectiles without one go for the chest, like sentry shots and extra pellets,
///     add NetworkedComponent if a client ever needs it on a projectile it didnt fire
/// </summary>
[RegisterComponent]
[Access(typeof(RMCAimedAttackSystem))]
public sealed partial class RMCProjectileAimComponent : Component
{
    [DataField]
    public RMCTargetZone Zone = RMCTargetZone.Chest;

    /// <summary>
    ///     it nearly missed the mob it was fired at so it lands on a random limb instead,
    ///     only the server sets this since only it deals projectile damage
    /// </summary>
    [DataField]
    public bool NearMiss;
}
