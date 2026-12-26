using System.Threading;
using Content.Server._RMC14.Rules.DistressSignal;
using Content.Server.Administration.Logs;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared._RMC14.Medical.Unrevivable;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared.Access.Systems;
using Content.Shared.Actions;
using Content.Shared.GameTicking;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Roles.Jobs;
using Robust.Server.GameObjects;
using Robust.Server.GameStates;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.CPUJob.JobQueues;
using Robust.Shared.CPUJob.JobQueues.Queues;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._RMC14.TacticalMap;

public sealed partial class TacticalMapSystem : SharedTacticalMapSystem
{
    private const double JobTime = 0.002;

    private static readonly EntProtoId LiveFeedPrototype = "RMCTacticalMapLiveFeed";

    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private AreaSystem _area = default!;
    [Dependency] private IComponentFactory _compFactory = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private CMDistressSignalRuleSystem _distressSignal = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedJobSystem _jobs = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedMarineSystem _marine = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedPowerReceiverSystem _powerReceiver = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private PvsOverrideSystem _pvsOverride = default!;
    [Dependency] private TacticalMapReplaySystem _replay = default!;
    [Dependency] private SquadSystem _squad = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private RMCUnrevivableSystem _unrevivable = default!;

    // shared by every job so together they stay within the 1 time limit
    private readonly JobQueue _jobQueue = new(JobTime);
    private CancellationTokenSource _jobCancel = new();
    private TimeSpan _announceCooldown;
    private TimeSpan _updateEvery;
    private TimeSpan _forceUpdateEvery;
    private TimeSpan _nextUpdate;
    private TimeSpan _nextForceUpdate;

    public override void Initialize()
    {
        base.Initialize();

        InitializeChannels();
        InitializeTracking();
        InitializeViewers();
        InitializeGrant();
        InitializeBaseMap();
        InitializeGhosts();

        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);

        Subs.CVar(_config,
            RMCCVars.RMCTacticalMapAnnounceCooldownSeconds,
            v => _announceCooldown = TimeSpan.FromSeconds(v),
            true);

        Subs.CVar(_config,
            RMCCVars.RMCTacticalMapUpdateEverySeconds,
            v => _updateEvery = TimeSpan.FromSeconds(v),
            true);

        Subs.CVar(_config,
            RMCCVars.RMCTacticalMapForceUpdateEverySeconds,
            v => _forceUpdateEvery = TimeSpan.FromSeconds(v),
            true);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        ShutdownViewers();
        CancelJobs();
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        CancelJobs();
        _dirtyTracked.Clear();
        _selfTracked.Clear();
        _viewerSessions.Clear();
        _actorSessions.Clear();
        _anySessionDirty = false;
        _nextForceUpdate = TimeSpan.Zero;
    }

    public override void Update(float frameTime)
    {
        UpdateBaseMaps();

        var time = _timing.CurTime;
        // full redo every so often in case an event was missed
        if (time >= _nextForceUpdate)
        {
            _nextForceUpdate = time + _forceUpdateEvery;
            ForceRefresh();
        }

        // blip moves are batched to this interval, a batch can take several ticks
        if (time >= _nextUpdate && _updateJob is not { Status: not JobStatus.Finished })
        {
            _nextUpdate = time + _updateEvery;
            StartUpdate();
        }

        _jobQueue.Process();

        RefreshDirtySessions();
    }

    private void CancelJobs()
    {
        _jobCancel.Cancel();
        _jobCancel = new CancellationTokenSource();
        _updateJob = null;
        _bakeJob = null;
    }

    private List<EntityUid> GetMaps()
    {
        var result = new List<EntityUid>();
        var maps = EntityQueryEnumerator<TacticalMapComponent>();
        while (maps.MoveNext(out var uid, out _))
        {
            result.Add(uid);
        }

        return result;
    }

    private void ForceRefresh()
    {
        CleanupOrphanChannels();

        var query = EntityQueryEnumerator<ActiveTacticalMapTrackedComponent>();
        while (query.MoveNext(out var uid, out var active))
        {
            active.AppearanceDirty = true;
            active.MembershipDirty = true;
            _dirtyTracked.Add(uid);
        }

        MarkAllSessionsDirty();
    }
}
