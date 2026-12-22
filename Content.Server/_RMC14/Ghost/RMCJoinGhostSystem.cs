using Content.Server.Ghost.Roles;
using Content.Shared._RMC14.Ghost;
using Content.Shared.Actions;
using Robust.Server.Player;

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
    }

    private void OnComponentRemove(Entity<RMCJoinGhostComponent> ent, ref ComponentRemove args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.Action);
    }

    private void OnAction(Entity<RMCJoinGhostComponent> ent, ref RMCJoinGhostActionEvent args)
    {
        if (_players.TryGetSessionByEntity(ent, out var session))
            _ghost.OpenEui(session);
    }
}
