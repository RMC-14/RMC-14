using Content.Server._RMC14.GameTicking;
using Content.Server.Chat.Managers;
using Content.Server.GameTicking;
using Content.Shared._RMC14.GameTicking;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.JoinXeno;
using Content.Shared._RMC14.Xenonids.Pheromones;
using Content.Shared.GameTicking;
using Robust.Shared.Player;

namespace Content.Server._RMC14.Xenonids.Pheromones;

public sealed partial class JoinXenoFromLobbySystem : EntitySystem
{
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private LarvaQueueSystem _larvaQueue = default!;
    [Dependency] private RMCGameTickerSystem _rmcGameTicker = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<JoinLarvaQueueRequest>(OnJoinLarvaQueue);
    }

    private void OnJoinLarvaQueue(JoinLarvaQueueRequest msg, EntitySessionEventArgs args)
    {
        if (!_rmcGameTicker.PlayerGameStatuses.TryGetValue(args.SenderSession.UserId, out var status) ||
            status == PlayerGameStatus.JoinedGame)
        {
            return;
        }

        var query = EntityQueryEnumerator<CMDistressSignalRuleComponent>();
        while (query.MoveNext(out _, out var comp))
        {
            if (!TryComp(comp.Hive, out HiveComponent? hive))
            {
                continue;
            }

            _gameTicker.JoinAsObserver(args.SenderSession);
            _larvaQueue.AddToLarvaQueueBack((comp.Hive, hive), args.SenderSession.UserId);
            break;
        }
    }
}
