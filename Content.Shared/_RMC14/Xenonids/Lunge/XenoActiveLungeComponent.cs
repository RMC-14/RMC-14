using System.Numerics;
using Content.Shared._RMC14.Pulling;
using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._RMC14.Xenonids.Lunge;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(XenoLungeSystem), typeof(RMCPullingSystem))]
public sealed partial class XenoActiveLungeComponent : Component
{
    [DataField, AutoNetworkedField]
    public MapCoordinates Origin;

    [DataField, AutoNetworkedField]
    public Vector2 Charge;

    [DataField, AutoNetworkedField]
    public EntityUid Target;

    [DataField, AutoNetworkedField]
    public MapCoordinates TargetCoordinates;

    [DataField, AutoNetworkedField]
    public float Range;

    [DataField, AutoNetworkedField]
    public TimeSpan StunTime;

    [DataField, AutoNetworkedField]
    public bool LungeHasBeenBlockedByBarbedBarricade;

    [DataField, AutoNetworkedField]
    public float DistanceToBypassBarbedBarricade = 1.25f;

    [DataField, AutoNetworkedField]
    public float DistanceBetweenBarbedBarricadeAndTarget;

    [DataField, AutoNetworkedField]
    public EntityUid? BarbedBarricade;

    [DataField, AutoNetworkedField]
    public MapCoordinates? BarbedBarricadeStopPosition;

    public bool AllowPullThroughBarbedBarricade;
}
