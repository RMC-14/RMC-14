using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Construction.Tunnel;
using Content.Shared.FixedPoint;
using Content.Shared.NPC.Prototypes;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Xenonids.Hive;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
[Access(typeof(SharedXenoHiveSystem), typeof(SharedXenoPylonSystem), typeof(XenoTunnelSystem))]
public sealed partial class HiveComponent : Component
{
    [DataField, AutoNetworkedField]
    public Dictionary<int, FixedPoint2> TierLimits = new()
    {
        [2] = 0.5,
        [3] = 0.2,
    };

    [DataField, AutoNetworkedField]
    public Dictionary<EntProtoId, int> FreeSlots = new() { ["CMXenoHivelord"] = 1, ["CMXenoCarrier"] = 1, ["CMXenoBurrower"] = 1 };

    [DataField, AutoNetworkedField]
    public Dictionary<EntProtoId, int> HiveStructureSlots = new() { ["HiveCoreXeno"] = 1, ["HiveClusterXeno"] = 8, ["HivePylonXeno"] = 2, ["HiveEggMorpherXeno"] = 6, ["HiveRecoveryNodeXeno"] = 6, ["HivePlasmaTreeXeno"] = 3 };

    [DataField, AutoNetworkedField]
    public Dictionary<TimeSpan, List<EntProtoId>> Unlocks = new();

    [DataField, AutoNetworkedField]
    public HashSet<EntProtoId> AnnouncedUnlocks = new();

    [DataField, AutoNetworkedField]
    public List<TimeSpan> AnnouncementsLeft = [];

    [DataField, AutoNetworkedField]
    public bool AnnouncedQueenDeathCooldownOver;

    [DataField, AutoNetworkedField]
    public bool AnnouncedNoQueenCooldownOver;

    [DataField, AutoNetworkedField]
    public bool AnnouncedHiveCoreCooldownOver;

    [DataField, AutoNetworkedField]
    public SoundSpecifier AnnounceSound = new SoundPathSpecifier("/Audio/_RMC14/Xeno/alien_distantroar_3.ogg", AudioParams.Default.WithVolume(-6));

    [DataField, AutoNetworkedField]
    public SoundSpecifier MarineAnnounceSound = new SoundCollectionSpecifier("XenoEchoRoar");

    [DataField, AutoNetworkedField]
    public bool SeeThroughContainers;

    [DataField, AutoNetworkedField]
    public EntityUid? CurrentQueen;

    [DataField, AutoNetworkedField]
    public TimeSpan? LastQueenDeath;

    [DataField, AutoNetworkedField]
    public TimeSpan NewQueenCooldown = TimeSpan.FromMinutes(5);

    [DataField, AutoNetworkedField]
    public TimeSpan NoQueenAlertTime = TimeSpan.FromMinutes(4);

    [DataField, AutoNetworkedField]
    public bool GotOvipositorPopup;

    [DataField, AutoNetworkedField]
    public TimeSpan NewCoreCooldown = TimeSpan.FromMinutes(5);

    [DataField, AutoNetworkedField]
    public TimeSpan PreSetupCutoff = TimeSpan.FromMinutes(20);

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan? NewCoreAt;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan? NewQueenAt;

    [DataField, AutoNetworkedField]
    public bool HijackSurged;

    [DataField, AutoNetworkedField]
    public Dictionary<string, EntityUid> HiveTunnels = new();

    [DataField, AutoNetworkedField]
    public int BurrowedLarva;

    /// <summary>
    /// In case there are too many xenos spawned, prevent this many burrowed from being created from late joins.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int BurrowedLarvaDebt;

    [DataField, AutoNetworkedField]
    public bool LateJoinGainLarva;

    [DataField, AutoNetworkedField]
    public FixedPoint2 LateJoinMarines;

    [DataField, AutoNetworkedField]
    public EntProtoId BurrowedLarvaId = "CMXenoLarva";

    [DataField, AutoNetworkedField]
    public HashSet<GibbedXenoInfo> GibbedXenos = new();

    [DataField, AutoNetworkedField]
    public Color Color = Color.White;

    [DataField, AutoNetworkedField]
    public HashSet<ProtoId<NpcFactionPrototype>> AlliedFactions = new();

    [DataField, AutoNetworkedField]
    public HashSet<EntityUid> AlliedHives = new();

    [DataField, AutoNetworkedField]
    public HashSet<ProtoId<NpcFactionPrototype>> BannedFactionAllies = new(HiveAlliableFactions.All);

    [DataField, AutoNetworkedField]
    public HashSet<int> BannedHiveSlots = new()
    {
        HiveSlots.Normal,
        HiveSlots.Corrupted,
        HiveSlots.Alpha,
        HiveSlots.Bravo,
        HiveSlots.Charlie,
        HiveSlots.Delta,
        HiveSlots.Renegade,
        HiveSlots.Forsaken,
    };

    [DataField, AutoNetworkedField]
    public bool TacticalMapAlwaysLive;

    [DataField, AutoNetworkedField]
    public int? LarvaQueueWaitSecondsOverride;

    [DataField, AutoNetworkedField]
    public bool AllowPlayerParasites = true;

    [DataField, AutoNetworkedField]
    public bool AllowNoQueenEvolution;

    [DataField, AutoNetworkedField]
    public bool AllowNoQueenActions;

    [DataField, AutoNetworkedField]
    public bool AllowQueenEvolution = true;

    [DataField, AutoNetworkedField]
    public bool EvolutionLocked;

    [DataField, AutoNetworkedField]
    public bool CanDelayRoundEnd = true;

    [DataField, AutoNetworkedField]
    public FixedPoint2? EvolutionPointsPerSecond;
}
