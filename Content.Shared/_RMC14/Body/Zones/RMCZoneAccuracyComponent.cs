using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.Body.Zones;

/// <summary>
///     shots at this mob lose hit chance for small zones and shots that nearly miss stray onto a random limb
///     nothing changes it after spawn so it only gets sent when a player first sees the mob
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCAimedAttackSystem))]
public sealed partial class RMCZoneAccuracyComponent : Component
{
    /// <summary>
    ///     how much hit chance a shot loses for the zone it lands on and zones not listed cost nothing
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<RMCTargetZone, FixedPoint2> Penalties = new()
    {
        [RMCTargetZone.Head] = 10,
        [RMCTargetZone.Eyes] = 20,
        [RMCTargetZone.Mouth] = 15,
        [RMCTargetZone.Abdomen] = 5,
        [RMCTargetZone.LeftArm] = 10,
        [RMCTargetZone.RightArm] = 10,
        [RMCTargetZone.LeftHand] = 15,
        [RMCTargetZone.RightHand] = 15,
        [RMCTargetZone.LeftLeg] = 10,
        [RMCTargetZone.RightLeg] = 10,
        [RMCTargetZone.LeftFoot] = 40,
        [RMCTargetZone.RightFoot] = 40,
    };

    /// <summary>
    ///     shots that roll within this much of missing the aimed zone still hit but stray onto a random limb
    /// </summary>
    [DataField, AutoNetworkedField]
    public FixedPoint2 NearMiss = 20;

    /// <summary>
    ///     whether shots that land on the aimed zone still pay for it
    ///     xenos dont so aiming at their legs costs nothing unless the shot strays
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool PenalizeDirectHits = true;
}
