using System.Numerics;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Fluids.Propulsion;

/// <summary>
///     put on a <see cref="RMCSprayPropellableComponent"/> while its flying
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(RMCSprayPropulsionSystem))]
public sealed partial class RMCActiveSprayPropelledComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid Rider;

    [DataField, AutoNetworkedField]
    public Vector2 Direction;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan CrashUntil;

    /// <summary>
    ///     did the riders client predict the launch
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Predicted;
}
