using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.GameTicking;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Actions;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Ghost;
using Content.Shared.Popups;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.JoinXeno;

public sealed partial class JoinXenoSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private DialogSystem _dialog = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private LarvaQueueSystem _larvaQueue = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedRMCGameTickerSystem _rmcGameTicker = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedGameTicker _gameTicker = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public int ClientQueueLength { get; private set; }
    public int ClientAvailableXenos { get; private set; }

    private TimeSpan _burrowedLarvaDeathTime;
    private TimeSpan _burrowedLarvaDeathIgnoreTime;

    private TimeSpan _nextStatusUpdate = TimeSpan.Zero;
    private TimeSpan _timeBetweenUpdates = TimeSpan.FromSeconds(0.5);

    public override void Initialize()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);

        SubscribeLocalEvent<JoinXenoComponent, MapInitEvent>(OnJoinXenoMapInit);
        SubscribeLocalEvent<JoinXenoComponent, JoinXenoActionEvent>(OnJoinXenoAction);
        SubscribeLocalEvent<JoinXenoComponent, JoinXenoBurrowedLarvaEvent>(OnJoinXenoBurrowedLarva);

        if (_net.IsClient)
        {
            SubscribeNetworkEvent<LarvaQueueStatusEvent>(OnLarvaQueueStatus);
        }
        else
        {
            SubscribeLocalEvent<RMCPlayerJoinedLobbyEvent>(OnPlayerJoinedLobby);
            SubscribeNetworkEvent<LarvaQueueStatusRequest>(OnLarvaQueueStatusRequest);
        }

        Subs.CVar(_config, RMCCVars.RMCLateJoinsBurrowedLarvaDeathTime, v => _burrowedLarvaDeathTime = TimeSpan.FromMinutes(v), true);
        Subs.CVar(_config, RMCCVars.RMCLateJoinsBurrowedLarvaDeathTimeIgnoreBeforeMinutes, v => _burrowedLarvaDeathIgnoreTime = TimeSpan.FromMinutes(v), true);
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        ClientAvailableXenos = 0;
        ClientQueueLength = 0;
        SendLarvaQueueStatus(null);
    }

    private void OnJoinXenoMapInit(Entity<JoinXenoComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.Action, ent.Comp.ActionId);
    }

    private void OnJoinXenoAction(Entity<JoinXenoComponent> ent, ref JoinXenoActionEvent args)
    {
        if (_net.IsClient)
            return;

        TryComp<ActorComponent>(ent, out var actor);

        var options = new List<DialogOption>();
        var hives = EntityQueryEnumerator<HiveComponent>();
        while (hives.MoveNext(out var hiveId, out var hive))
        {
            var inQueue = actor != null && _larvaQueue.IsAlreadyQueued(actor.PlayerSession.UserId, hiveId);
            string optionText;
            if (inQueue && actor != null)
            {
                var pos = _larvaQueue.GetQueuePosition(actor.PlayerSession.UserId, hiveId);
                if (pos > 0)
                {
                    optionText = $"Leave Larva Queue for ({Name(hiveId)})\n[Position: {pos}]";
                }
                else
                {
                    var remaining = _larvaQueue.GetPreQueueTimeRemaining(actor.PlayerSession.UserId, hiveId);
                    optionText = remaining.HasValue
                        ? $"Leave Larva Queue for ({Name(hiveId)})\n[Waiting: {remaining.Value.TotalSeconds:F0}s remaining]"
                        : $"Leave Larva Queue for ({Name(hiveId)})";
                }
            }
            else
            {
                optionText = $"Join Larva Queue for ({Name(hiveId)})";
            }

            options.Add(new DialogOption(optionText, new JoinLarvaQueueEvent(GetNetEntity(hiveId))));
        }

        _dialog.OpenOptions(ent, "Join as Xeno", options, "Available Hives");
    }

    public bool CanJoinXeno(EntityUid user)
    {
        if (!TryComp<GhostComponent>(user, out var ghostComp))
            return false;

        if (HasComp<JoinXenoCooldownIgnoreComponent>(user))
            return true;

        // If the game has been going on longer than the death ignore time, then check how long since the ghost has died
        if (_gameTicker.RoundDuration() > _burrowedLarvaDeathIgnoreTime)
        {
            var timeSinceDeath = _timing.RealTime.Subtract(ghostComp.TimeOfDeath);

            if (timeSinceDeath < _burrowedLarvaDeathTime)
            {
                var msg = Loc.GetString("rmc-xeno-ui-burrowed-need-time", ("seconds", _burrowedLarvaDeathTime.TotalSeconds - (int)timeSinceDeath.TotalSeconds));
                _popup.PopupEntity(msg, user, user, PopupType.MediumCaution);
                return false;
            }
        }

        return true;
    }

    private void OnJoinXenoBurrowedLarva(Entity<JoinXenoComponent> ent, ref JoinXenoBurrowedLarvaEvent args)
    {
        if (!TryGetEntity(args.Hive, out var hive) ||
            !TryComp(hive, out HiveComponent? hiveComp) ||
            !TryComp(ent, out ActorComponent? actor))
        {
            return;
        }

        _hive.JoinBurrowedLarva((hive.Value, hiveComp), actor.PlayerSession);
    }

    private void OnLarvaQueueStatus(LarvaQueueStatusEvent ev)
    {
        ClientAvailableXenos = ev.AvailableXenos;
        ClientQueueLength = ev.QueueLength;
    }

    private void OnPlayerJoinedLobby(ref RMCPlayerJoinedLobbyEvent ev)
    {
        SendLarvaQueueStatus(ev.Player);
    }

    private void OnLarvaQueueStatusRequest(LarvaQueueStatusRequest msg, EntitySessionEventArgs args)
    {
        SendLarvaQueueStatus(args.SenderSession);
    }

    private void SendLarvaQueueStatus(ICommonSession? to)
    {
        if (_net.IsClient)
            return;

        var statusEv = new LarvaQueueStatusEvent(ClientQueueLength, ClientAvailableXenos);
        if (to != null)
        {
            RaiseNetworkEvent(statusEv, to);
            return;
        }

        var filter = Filter.Empty()
            .AddWhere(s =>
                _rmcGameTicker.PlayerGameStatuses.GetValueOrDefault(s.UserId) != PlayerGameStatus.JoinedGame);
        RaiseNetworkEvent(statusEv, filter);
    }

    public void RequestBurrowedLarvaStatus()
    {
        if (_net.IsServer)
            return;

        var ev = new LarvaQueueStatusRequest();
        RaiseNetworkEvent(ev);
    }

    public void ClientJoinLarvaQueue()
    {
        if (_net.IsServer)
            return;

        var ev = new JoinLarvaQueueRequest();
        RaiseNetworkEvent(ev);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_net.IsClient)
            return;

        if (_timing.CurTime < _nextStatusUpdate)
            return;

        _nextStatusUpdate = _timing.CurTime + _timeBetweenUpdates;
        var query = EntityQueryEnumerator<ActiveGameRuleComponent, CMDistressSignalRuleComponent, GameRuleComponent>();
        while (query.MoveNext(out _, out var comp, out _))
        {
            if (!TryComp(comp.Hive, out HiveComponent? hive))
                continue;

            var queueLength = _larvaQueue.GetQueueLength((comp.Hive, hive));
            var available = _larvaQueue.GetAvailableBodiesCount((comp.Hive, hive)) + hive.BurrowedLarva;

            if (queueLength == ClientQueueLength
                && available == ClientAvailableXenos)
                break;

            ClientQueueLength = queueLength;
            ClientAvailableXenos = available;

            SendLarvaQueueStatus(null);

            break;
        }
    }
}
