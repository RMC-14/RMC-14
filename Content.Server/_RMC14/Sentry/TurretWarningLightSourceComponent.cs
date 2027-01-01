namespace Content.Server._RMC14.Sentry;

/// <summary>
/// an lz turret that keeps the turret warning lights near it on while its awake
/// </summary>
[RegisterComponent]
[Access(typeof(TurretWarningLightSystem))]
public sealed partial class TurretWarningLightSourceComponent : Component
{
    /// <summary>
    /// the warning lights this turret is keeping on
    /// </summary>
    [DataField]
    public HashSet<EntityUid> Lights = new();
}
