using Content.Server.Ghost.Roles;
using Content.Shared._RMC14.Ghost;
using Content.Shared.Actions;
using Robust.Server.Player;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.Ghost;

public sealed partial class RMCJoinGhostSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private GhostRoleSystem _ghost = default!;
    [Dependency] private IPlayerManager _players = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<RMCJoinGhostComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<RMCJoinGhostComponent, ComponentRemove>(OnComponentRemove);
        SubscribeLocalEvent<RMCJoinGhostComponent, RMCJoinGhostActionEvent>(OnAction);
    }

    private void OnMapInit(Entity<RMCJoinGhostComponent> ent, ref MapInitEvent args)
    {
        _actions.AddAction(ent, ref ent.Comp.Action, ent.Comp.ActionId);
        UpdateCount(ent, _ghost.GetGhostRoleCount());
    }

    private void OnComponentRemove(Entity<RMCJoinGhostComponent> ent, ref ComponentRemove args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.Action);
    }

    private void UpdateCount(Entity<RMCJoinGhostComponent> ent, int count)
    {
        if (ent.Comp.Action is not { } action)
            return;

        var n = int.Min(9, count);
        _actions.SetIcon(action, new SpriteSpecifier.Rsi(ent.Comp.NumberingResource, n.ToString()));
    }

    private void OnAction(Entity<RMCJoinGhostComponent> ent, ref RMCJoinGhostActionEvent args)
    {
        if (_players.TryGetSessionByEntity(ent, out var session))
            _ghost.OpenEui(session);
    }

    public void UpdateAll(int count)
    {
        var components = EntityQueryEnumerator<RMCJoinGhostComponent>();
        while (components.MoveNext(out var uid, out var comp))
        {
            UpdateCount((uid, comp), count);
        }
    }
}
