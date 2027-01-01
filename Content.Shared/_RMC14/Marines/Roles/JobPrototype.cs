using Content.Shared._RMC14.Item;
using Content.Shared._RMC14.Marines.Roles.Ranks;
using Content.Shared._RMC14.Medal;
using Content.Shared._RMC14.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

// ReSharper disable CheckNamespace
namespace Content.Shared.Roles;
// ReSharper restore CheckNamespace

public sealed partial class JobPrototype : IInheritingPrototype, ICMSpecific
{
    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<JobPrototype>))]
    public string[]? Parents { get; private set; }

    [NeverPushInheritance]
    [AbstractDataField]
    public bool Abstract { get; private set; }

    [DataField]
    public bool IsCM { get; private set; }

    [DataField]
    public bool HasSquad;

    [DataField]
    public bool HasIcon = true;

    [DataField]
    public bool Hidden;

    [DataField]
    public int? OverwatchSortPriority;

    [DataField]
    public bool OverwatchShowName;

    [DataField]
    public LocId? OverwatchRoleName { get; private set; }

    /// <summary>
    /// Should this job have rank preferences appear in the preferences menu?
    /// </summary>
    [DataField]
    public bool SetRankPreference { get; private set; } = false;

    [DataField]
    public bool AllowLowestRank { get; private set; } = false;

    [DataField]
    public string? SpawnMenuRoleName;

    [ViewVariables(VVAccess.ReadOnly)]
    public string? SpawnMenuRoleNameLocalized => SpawnMenuRoleName is { } ? Loc.GetString(SpawnMenuRoleName) : null;

    [DataField]
    public string? NewToJobInfo;

    [DataField]
    public Dictionary<ProtoId<RankPrototype>, HashSet<JobRequirement>?>? Ranks;

    [DataField]
    public Dictionary<RMCPlaytimeMedalType, EntProtoId>? Medals;

    [DataField]
    public readonly Dictionary<ProtoId<RankPrototype>, EntProtoId>? Pins;

    [DataField]
    public float RoleWeight;

    [DataField]
    public ProtoId<StartingGearPrototype>? DummyStartingGear { get; private set; }

    [DataField]
    public LocId? Greeting;

    /// <summary>
    /// RMC14 for arrival notification sound if <see cref="JoinNotifyCrew"/> true.
    /// </summary>
    [DataField]
    public SoundSpecifier LatejoinArrivalSound { get; private set; } = new SoundPathSpecifier("/Audio/_RMC14/Announcements/ARES/sound_misc_boatswain.ogg");

    /// <summary>
    /// This field logically identifies the level in the Marine command hierarchy when delegating the Operation Commander's authority.
    /// A value of 0 implies that is not a Marine or Marine is not eligible to assume Operation Commander's authority.
    /// </summary>
    [DataField]
    public int MarineAuthorityLevel { get; private set; } = 0;

    [DataField]
    public ProtoId<JobPrototype>? UseLoadoutOfJob;

    [DataField]
    [NeverPushInheritance]
    public bool BasePlaytimeTracker;

    [DataField]
    public ProtoId<JobPrototype>? WhitelistParent;

    /// <summary>
    /// Starting gear that is given when the map has a certain camoflage enabled.
    /// </summary>
    [DataField]
    public Dictionary<CamouflageType, ProtoId<StartingGearPrototype>>? CamouflageStartingGear;

    [DataField]
    public LocId? FirstDeploymentAssignment;
}
