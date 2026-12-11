using Content.Shared._RMC14.Body.Zones;
using Content.Shared.FixedPoint;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Body.Limbs;

/// <summary>
///     what a limb is, how much it can take, what it hangs off and how likely random hits and explosions land on it,
///     and how much brute it needs on it already before a hit can break its bone
/// </summary>
[DataRecord]
[Serializable, NetSerializable]
public readonly partial record struct RMCLimbDefinition(
    FixedPoint2 MaxHealth,
    RMCTargetZone? Parent,
    float HitWeight,
    float ExplosionWeight,
    FixedPoint2 BreakThreshold);
