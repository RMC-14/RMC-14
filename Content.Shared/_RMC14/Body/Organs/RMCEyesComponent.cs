using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Body.Organs;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCOrganSystem))]
public sealed partial class RMCEyesComponent : Component
{
    [DataField, AutoNetworkedField]
    public TimeSpan BlindTime = TimeSpan.FromSeconds(40);

    /// <summary>
    ///     how far eye surgery got,
    ///     kept on the eyes so a surgery that got stopped carries on from there
    /// </summary>
    [DataField, AutoNetworkedField]
    public RMCEyeSurgeryStep SurgeryStep;

    /// <summary>
    ///     what welding does to the eyes from the least eye protection to the most,
    ///     only the first one that fits happens
    /// </summary>
    [DataField]
    public List<RMCWeldGlare> WeldGlares = new();

    [DataField, AutoNetworkedField]
    public FixedPoint2 SoreDamage = 5;

    [DataField, AutoNetworkedField]
    public LocId SorePopup = "rmc-organ-eyes-sore";

    [DataField, AutoNetworkedField]
    public LocId BruisedPopup = "rmc-organ-eyes-bruised";

    [DataField, AutoNetworkedField]
    public LocId BrokenPopup = "rmc-organ-eyes-broken";
}
