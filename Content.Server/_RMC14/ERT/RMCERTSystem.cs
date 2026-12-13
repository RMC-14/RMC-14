using System.Linq;
using System.Numerics;
using System.Text;
using Content.Server._RMC14.Dropship;
using Content.Server._RMC14.Marines;
using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Server.Administration.Managers;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Server.Ghost;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Humanoid.Components;
using Content.Server.Humanoid.Systems;
using Content.Server.Mind;
using Content.Server.Popups;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Station.Systems;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.ActionBlocker;
using Content.Shared._RMC14.AlertLevel;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.ERT;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.Marines.GroundsideOperations;
using Content.Shared._RMC14.Rules;
using Content.Shared.Buckle;
using Content.Shared.Database;
using Content.Shared.Doors.Components;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.Prototypes;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.Enums;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.ERT;

/// <summary>
/// Orchestrates the full ERT flow: request creation, admin approval, roster planning, ghost-role recruitment, shuttle launch and cleanup.
/// </summary>
public sealed partial class RMCERTSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IAdminManager _adminManager = default!;
    [Dependency] private RMCAlertLevelSystem _alertLevel = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IComponentFactory _componentFactory = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private DialogSystem _dialog = default!;
    [Dependency] private DropshipSystem _dropship = default!;
    [Dependency] private EntityLookupSystem _entityLookup = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private GhostSystem _ghost = default!;
    [Dependency] private GhostRoleSystem _ghostRoles = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedAccessSystem _idAccess = default!;
    [Dependency] private SharedIdCardSystem _idCards = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MapLoaderSystem _mapLoader = default!;
    [Dependency] private MapSystem _map = default!;
    [Dependency] private MarineAnnounceSystem _marineAnnounce = default!;
    [Dependency] private ILocalizationManager _loc = default!;
    [Dependency] private MindSystem _mind = default!;
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private RandomHumanoidSystem _randomHumanoid = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private SharedBuckleSystem _buckle = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private WarshipSystem _warship = default!;

    private readonly Dictionary<EntProtoId<RMCERTCallComponent>, RMCERTCall> _calls = new();
    private readonly Dictionary<Guid, RMCERTRequest> _requests = new();
    private readonly Dictionary<EntityUid, TimeSpan> _sourceCooldowns = new();
    private readonly HashSet<ICommonSession> _queuedPendingAdminNotifications = [];
    private readonly HashSet<EntityUid> _shuttleSpawnObstacles = [];

    private MapId? _ertMap;
    private int _loadedShuttles;
    private TimeSpan _nextRequestUpdate;

    private static readonly TimeSpan RequestUpdateInterval = TimeSpan.FromSeconds(1);

    private static readonly SoundPathSpecifier DistressBeaconSound = new("/Audio/_RMC14/AI/distressbeacon.ogg");
    private static readonly SoundPathSpecifier DistressReceivedSound = new("/Audio/_RMC14/AI/distressreceived.ogg");
    private static readonly SoundPathSpecifier AdminRequestSound = new("/Audio/_RMC14/Effects/sos-morse-code.ogg");
    private static readonly EntProtoId ERTShuttleReturnDestinationPrototype = "RMCERTShuttleReturnDestination";
    private static readonly EntProtoId ERTShuttleReturnDestinationSmallPrototype = "RMCERTShuttleReturnDestinationSmall";
    private static readonly EntProtoId ERTShuttleReturnDestinationBigPrototype = "RMCERTShuttleReturnDestinationBig";
    // AdminManager raises OnPermsChanged before the client enables admin chat filters.
    private static readonly TimeSpan PendingAdminNotificationDelay = TimeSpan.FromSeconds(1);

    /// <inheritdoc />
    public override void Initialize()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<DropshipArrivedAtDestinationEvent>(OnDropshipArrivedAtDestination);

        SubscribeLocalEvent<RMCERTDistressBeaconComponent, UseInHandEvent>(OnHandheldUse);
        SubscribeLocalEvent<ActorComponent, RMCERTHandheldDistressReasonEvent>(OnHandheldReason);
        SubscribeLocalEvent<RMCERTMemberComponent, MindAddedMessage>(OnERTMindAdded);
        SubscribeLocalEvent<RMCERTShuttleComponent, FTLRequestEvent>(OnERTShuttleFTLRequested);
        SubscribeLocalEvent<RMCERTShuttleComponent, FTLStartedEvent>(OnERTShuttleFTLStarted);
        SubscribeLocalEvent<ActorComponent, RMCERTConsoleDistressReasonEvent>(OnConsoleReason);
        Subs.BuiEvents<MarineCommunicationsComputerComponent>(MarineCommunicationsComputerUI.Key, subs =>
        {
            subs.Event<MarineCommunicationsDistressBeaconMsg>(OnMarineCommunicationsDistressBeacon);
        });
        Subs.BuiEvents<GroundsideOperationsConsoleComponent>(GroundsideOperationsConsoleUi.Key, subs =>
        {
            subs.Event<MarineCommunicationsDistressBeaconMsg>(OnGroundsideOperationsDistressBeacon);
        });

        _adminManager.OnPermsChanged += OnAdminPermsChanged;
        _playerManager.PlayerStatusChanged += OnPlayerStatusChanged;
        ValidatePrototypes();
    }

    /// <inheritdoc />
    public override void Shutdown()
    {
        base.Shutdown();

        _adminManager.OnPermsChanged -= OnAdminPermsChanged;
        _playerManager.PlayerStatusChanged -= OnPlayerStatusChanged;
    }

    /// <inheritdoc />
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextRequestUpdate)
            return;

        _nextRequestUpdate = _timing.CurTime + RequestUpdateInterval;

        foreach (var request in _requests.Values.ToArray())
        {
            TryAutoResolvePendingRequest(request);

            if (request.State != RMCERTRequestState.Recruiting)
                continue;

            if (request.SelectedCall is not { } callId || !_calls.TryGetValue(callId, out var call))
                continue;

            if (!call.Comp.AutoLaunch)
                continue;

            if (_timing.CurTime < request.NextAutoLaunchAttempt)
                continue;

            TryAutoLaunch(request.Id);
        }
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        _requests.Clear();
        _sourceCooldowns.Clear();
        _queuedPendingAdminNotifications.Clear();
        _ertMap = null;
        _loadedShuttles = 0;
        _nextRequestUpdate = TimeSpan.Zero;
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs ev)
    {
        if (ev.WasModified<EntityPrototype>())
            ValidatePrototypes();
    }
}
