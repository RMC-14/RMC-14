using Content.Shared._RMC14.Body.Zones;
using Content.Shared.FixedPoint;

namespace Content.Shared._RMC14.Body.Limbs;

/// <summary>
///     raised on the mob on the server for each limb the damage reached once the damage has been split across limbs,
///     brute and burn are what landed on the limb and incoming brute is all the brute that reached it,
///     what spilled past it onto the next limb included so a full limb still gets this with nothing landing on it,
///     organ brute is what went to an organ inside instead of the limb and is already taken out of incoming brute,
///     spillover is damage passed on from a full limb and should never take the limb it lands on off
/// </summary>
[ByRefEvent]
public readonly record struct RMCLimbDamagedEvent(
    RMCTargetZone Zone,
    FixedPoint2 Brute,
    FixedPoint2 Burn,
    FixedPoint2 IncomingBrute,
    FixedPoint2 OrganBrute,
    RMCLimbHit Hit,
    bool Spillover,
    EntityUid? Origin,
    EntityUid? Tool);
