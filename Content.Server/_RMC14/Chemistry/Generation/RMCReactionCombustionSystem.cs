using Content.Shared._RMC14.Chemistry.Generation;
using Robust.Shared.Timing;

namespace Content.Server._RMC14.Chemistry.Generation;

public sealed partial class RMCReactionCombustionSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private RMCChemVolatilesSystem _volatiles = default!;

    private readonly List<Entity<RMCPendingCombustionComponent>> _toRelease = new();

    public override void Update(float frameTime)
    {
        _toRelease.Clear();
        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<RMCPendingCombustionComponent>();
        while (query.MoveNext(out var uid, out var pending))
        {
            if (time >= pending.ReleaseAt)
                _toRelease.Add((uid, pending));
        }

        foreach (var ent in _toRelease)
        {
            if (TerminatingOrDeleted(ent))
                continue;

            var pending = ent.Comp;
            RemComp<RMCPendingCombustionComponent>(ent);
            _volatiles.Combust(pending.Coordinates, pending.Radius, pending.Intensity, pending.Duration, pending.Color, pending.Sound);
        }
    }
}
