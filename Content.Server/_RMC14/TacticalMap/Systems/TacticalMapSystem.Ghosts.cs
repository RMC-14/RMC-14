using Content.Shared._RMC14.Medical.Unrevivable;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared.Atmos.Rotting;
using Content.Shared.Ghost;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;

namespace Content.Server._RMC14.TacticalMap;

public sealed partial class TacticalMapSystem
{
    private void InitializeGhosts()
    {
        SubscribeLocalEvent<TacticalMapLiveWhenUnrevivableComponent, TacticalMapCollectAccessEvent>(OnLiveWhenUnrevivableCollectAccess);
    }

    private void OnLiveWhenUnrevivableCollectAccess(Entity<TacticalMapLiveWhenUnrevivableComponent> ent, ref TacticalMapCollectAccessEvent args)
    {
        if (!HasRevivableBody(ent))
            args.Live = true;
    }

    private bool HasRevivableBody(EntityUid ghost)
    {
        if (!TryComp(ghost, out GhostComponent? ghostComp) || !ghostComp.CanReturnToBody)
            return false;

        if (!TryComp(ghost, out VisitingMindComponent? visiting) ||
            !TryComp(visiting.MindId, out MindComponent? mind) ||
            mind.OwnedEntity is not { } body ||
            TerminatingOrDeleted(body))
        {
            return false;
        }

        if (!TryComp(body, out MobStateComponent? mobState))
            return false;

        if (!_mobState.IsDead(body, mobState))
            return true;

        return HasComp<RMCRevivableComponent>(body) &&
               !_unrevivable.IsUnrevivable(body) &&
               !HasComp<RottingComponent>(body);
    }
}
