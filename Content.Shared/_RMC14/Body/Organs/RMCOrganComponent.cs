using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Body.Organs;

/// <summary>
///     an organ that can be hurt and acts up the more hurt it is,
///     the organs own component like the heart or the lungs says which organ it is
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCOrganSystem))]
public sealed partial class RMCOrganComponent : Component
{

    [DataField, AutoNetworkedField]
    public FixedPoint2 Damage;

    /// <summary>
    ///     what the damage comes to, kept so anything that cares only hears about it when it changes
    /// </summary>
    [DataField, AutoNetworkedField]
    public RMCOrganStatus Status;


    [DataField, AutoNetworkedField]
    public FixedPoint2 LittleBruisedDamage = 1;


    [DataField, AutoNetworkedField]
    public FixedPoint2 BruisedDamage = 10;


    [DataField, AutoNetworkedField]
    public FixedPoint2 BrokenDamage = 30;

    /// <summary>
    ///     how much of any damage the organ actually takes, robotic organs shrug some of it off
    /// </summary>
    [DataField, AutoNetworkedField]
    public float DamageMultiplier = 1;

    [DataField, AutoNetworkedField]
    public bool Robotic;

    [DataField, AutoNetworkedField]
    public TimeSpan EffectsEvery = TimeSpan.FromSeconds(2);
}
