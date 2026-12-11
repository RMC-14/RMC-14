using Content.Shared.FixedPoint;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Body.Limbs;

/// <summary>
///     the damage on one limb and anything else wrong with it, like a broken bone or a splint
/// </summary>
[DataRecord]
[Serializable, NetSerializable]
public readonly partial record struct RMCLimb(FixedPoint2 Brute, FixedPoint2 Burn, RMCLimbFlags Flags);
