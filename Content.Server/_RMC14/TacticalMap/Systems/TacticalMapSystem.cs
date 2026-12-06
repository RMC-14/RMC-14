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

    [Dependency] private readonly AccessReaderSystem _access = default!;
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly IAdminLogManager _adminLog = default!;
    [Dependency] private readonly AreaSystem _area = default!;
    [Dependency] private readonly IComponentFactory _compFactory = default!;
    [Dependency] private readonly IConfigurationManager _config = default!;
    [Dependency] private readonly CMDistressSignalRuleSystem _distressSignal = default!;
    [Dependency] private readonly SharedInteractionSystem _interaction = default!;
    [Dependency] private readonly InventorySystem _inventory = default!;
    [Dependency] private readonly SharedJobSystem _jobs = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly SharedMarineSystem _marine = default!;
    [Dependency] private readonly MetaDataSystem _metaData = default!;
    [Dependency] private readonly SharedMindSystem _mind = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly SharedPhysicsSystem _physics = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly SharedPowerReceiverSystem _powerReceiver = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly PvsOverrideSystem _pvsOverride = default!;
    [Dependency] private readonly TacticalMapReplaySystem _replay = default!;
    [Dependency] private readonly SquadSystem _squad = default!;
    [Dependency] private readonly IGameTiming _timing = default!;
    [Dependency] private readonly TransformSystem _transform = default!;
    [Dependency] private readonly RMCUnrevivableSystem _unrevivable = default!;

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
