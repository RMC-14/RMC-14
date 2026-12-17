using Content.Shared._RMC14.Announce;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.Overwatch;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
[Access(typeof(SharedOverwatchConsoleSystem))]
public sealed partial class OverwatchConsoleComponent : Component
{
    public const int MaxSavedLocationCount = 5;

    [DataField, AutoNetworkedField]
    public NetEntity? Squad;

    [DataField, AutoNetworkedField]
    public string? Operator;

    [DataField, AutoNetworkedField]
    public OverwatchLocation? Location;

    [DataField, AutoNetworkedField]
    public bool ShowDead = true;

    [DataField, AutoNetworkedField]
    public bool ShowHidden;

    [DataField, AutoNetworkedField]
    public HashSet<NetEntity> Hidden = new();

    [DataField, AutoNetworkedField]
    public OverwatchSavedLocation?[] SavedSupplyDropLocations = new OverwatchSavedLocation?[MaxSavedLocationCount];

    [DataField, AutoNetworkedField]
    public OverwatchSavedLocation?[] SavedOrbitalLocations = new OverwatchSavedLocation?[MaxSavedLocationCount];

    [DataField, AutoNetworkedField]
    public TimeSpan MessageCooldown = TimeSpan.FromSeconds(0.5);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan LastObjectiveUpdate;

    [DataField, AutoNetworkedField]
    public bool CanMessageSquad = true;

    [DataField]
    public EntProtoId<RMCAnnouncementPresetComponent>? AnnouncementOverlay = "RMCAnnouncementOverwatch";

    [DataField, AutoNetworkedField]
    public bool ShowAntiAirStatus;

    [DataField, AutoNetworkedField]
    public bool HasOrbital;

    [DataField, AutoNetworkedField]
    public bool OrbitalSafetyEngaged;

    [DataField, AutoNetworkedField]
    public Vector2i OrbitalCoordinates;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextOrbitalLaunch;

    [DataField]
    public string Group = "UNMC";

    [DataField, AutoNetworkedField]
    public bool CanOrbitalBombardment = true;
}
