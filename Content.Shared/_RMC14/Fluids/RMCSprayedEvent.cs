using System.Numerics;

namespace Content.Shared._RMC14.Fluids;

/// <summary>
///     raised on a sprayer after it actually sprayed
/// </summary>
/// <param name="User">who sprayed it</param>
/// <param name="Direction">normalized world direction of the spray</param>
/// <param name="HitUser">did they spray themselves but guns always say yes</param>
/// <param name="Predicted">does their client raise this too</param>
[ByRefEvent]
public readonly record struct RMCSprayedEvent(EntityUid User, Vector2 Direction, bool HitUser, bool Predicted);
