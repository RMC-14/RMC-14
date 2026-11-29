using System;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Vehicle;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
[Access(typeof(GridVehicleMoverSystem))]
public sealed partial class VehicleBumpedComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityUid? Vehicle;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan Until;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextSlowdown;

    [DataField, AutoNetworkedField]
    public bool PassedOver;

    [DataField, AutoNetworkedField]
    public bool BlocksVehicle;

    [DataField, AutoNetworkedField]
    public bool Reanchor;
}
