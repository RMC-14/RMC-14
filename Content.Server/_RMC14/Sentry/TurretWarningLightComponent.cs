namespace Content.Server._RMC14.Sentry;

/// <summary>
/// a mapped light that comes on when the lz turrets near it wake up from a dropship landing,
/// and goes dark once all of those turrets are gone
/// </summary>
[RegisterComponent]
[Access(typeof(TurretWarningLightSystem))]
public sealed partial class TurretWarningLightComponent : Component
{
    /// <summary>
    /// how many tiles away an awake turret can be and still keep this light on
    /// </summary>
    [DataField]
    public float Range = 15;

    [DataField]
    public HashSet<EntityUid> Turrets = new();
}
