using System.Numerics;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Fluids.Propulsion;

/// <summary>
///     Added to a <see cref="RMCSprayPropellableComponent"/> while it is being propelled.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause]
[Access(typeof(RMCSprayPropulsionSystem))]
public sealed partial class RMCActiveSprayPropelledComponent : Component
{
    [DataField]
    public EntityUid Rider;

    [DataField]
    public Vector2 Direction;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan CrashUntil;
}
