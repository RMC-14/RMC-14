using Content.Shared._RMC14.Dropship.AttachmentPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Dropship.Weapon;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true, true)]
[Access(typeof(SharedDropshipWeaponSystem))]
public sealed partial class DropshipTerminalWeaponsComponent : Component
{
    public const int MaxSearchLength = 16;
    public const int TargetsPerPage = 5;
    public const int MissionsPerPage = 10;
    public const int StrikeMissionsPerPage = 4;

    [DataField, AutoNetworkedField]
    public Screen ScreenOne;

    [DataField, AutoNetworkedField]
    public Screen ScreenTwo;

    [DataField, AutoNetworkedField]
    public NetEntity? Target;

    [DataField, AutoNetworkedField]
    public Vector2i Offset;

    [DataField, AutoNetworkedField]
    public Vector2i OffsetLimit = new(12, 12);

    [DataField, AutoNetworkedField]
    public List<TargetEnt> Targets = new();

    [DataField, AutoNetworkedField]
    public HashSet<NetEntity> UnreadTargets = new();

    [DataField, AutoNetworkedField]
    public HashSet<NetEntity> HiddenTargets = new();

    [DataField, AutoNetworkedField]
    public List<TargetEnt> Medevacs = new();

    [DataField, AutoNetworkedField]
    public List<TargetEnt> Fultons = new();

    [DataField, AutoNetworkedField]
    public bool NightVision;

    [DataField, AutoNetworkedField]
    public TimeSpan LingeringCameraDuration = TimeSpan.FromSeconds(5);

    /// <summary>
    ///     The entity being looked at by the camera view.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? CameraTarget;

    /// <summary>
    ///     A list of all fire missions currently stored on this component.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<FireMissionData> FireMissions = [];

    [DataField, AutoNetworkedField]
    public int NextFireMissionId = 1;

    [DataField]
    public int MaxFireMissions = 20;

    /// <summary>
    ///     Time that must remain in the travel phase when a fire mission starts.
    /// </summary>
    [DataField]
    public TimeSpan MinFireMissionTravelTime = TimeSpan.FromSeconds(15);

    /// <summary>
    ///     The lowest timing at which a weapon offset can be set.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int MinTiming = 1;

    /// <summary>
    ///     The number of steps in a fire mission.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int MaxTiming = 12;

    /// <summary>
    ///     The offsets allowed to be used for a weapon during a fire mission based on the <see cref="DropshipWeaponPointLocation"/>
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<DropshipWeaponPointLocation, List<int?>> AllowedOffsets = new()
    {
        { DropshipWeaponPointLocation.PortFore, new List<int?> { -6, -5, -4, -3, -2, -1, 0, null } },
        { DropshipWeaponPointLocation.PortWing, new List<int?> { -6, -5, -4, -3, -2, -1, 0, null } },
        { DropshipWeaponPointLocation.StarboardFore, new List<int?> { null, 0, 1, 2, 3, 4, 5, 6 } },
        { DropshipWeaponPointLocation.StarboardWing, new List<int?> { null, 0, 1, 2, 3, 4, 5, 6 } },
    };

    /// <summary>
    ///     The direction in which the fire mission will advance.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Direction StrikeVector = Direction.North;

    /// <summary>
    ///     The max length of a fire mission's name. Values higher than 40 might mess up how some of the UI looks.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int MaxFireMissionNameLength = 40;

    [DataRecord]
    [Serializable, NetSerializable]
    public partial record struct Screen(
        DropshipTerminalWeaponsScreen State,
        NetEntity? Weapon,
        NetEntity? System,
        bool QuickMode,
        int? FireMissionId,
        int? ViewingMissionId,
        NetEntity? EditorWeapon,
        DropshipTargetSource? Filter = null,
        bool ShowHidden = false,
        string? Search = null,
        int TargetPage = 0,
        int SearchPage = 0,
        int MedevacPage = 0,
        int FultonPage = 0,
        int MissionPage = 0,
        int StrikePage = 0
    );

    [DataRecord]
    [Serializable, NetSerializable]
    public readonly partial record struct TargetEnt(
        NetEntity Id,
        string Name,
        DropshipTargetSource Source,
        DropshipTargetStatus Status
    );
}

[Serializable, NetSerializable]
public enum DropshipTargetSource : byte
{
    Laser,
    Flare,
    Jima,
    Other,
    Medevac,
    Fulton,
}

[Serializable, NetSerializable]
public enum DropshipTargetStatus : byte
{
    Available,
    DirectFireBlocked,
    CameraOnly,
    OutsideArea,
}

[Serializable, NetSerializable]
public readonly record struct WeaponOffsetData(
    NetEntity WeaponId,
    int Step,
    int Offset
);

[Serializable, NetSerializable]
public readonly record struct FireMissionData(
    int Id,
    string Name,
    int LengthTiles,
    List<WeaponOffsetData> WeaponOffsets
)
{
    public static bool IsValidLength(int lengthTiles, int totalSteps)
    {
        return lengthTiles >= 1 && lengthTiles <= totalSteps;
    }

    /// <summary>
    ///     Returns the tile number for this step. Tile 1 is the target position with the camera offset applied.
    /// </summary>
    public static int GetTileForStep(int step, int totalSteps, int lengthTiles)
    {
        return (int) Math.Ceiling((double) step * lengthTiles / totalSteps);
    }
}

[Serializable, NetSerializable]
public enum DropshipWeaponStrikeType
{
    Direct,
    FireMission,
}
