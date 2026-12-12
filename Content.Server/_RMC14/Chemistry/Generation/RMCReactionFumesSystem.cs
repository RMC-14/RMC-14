using Content.Server.Fluids.EntitySystems;
using Content.Server.Spreader;
using Content.Shared._RMC14.Chemistry.Generation;
using Content.Shared.Chemistry.Components;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.FixedPoint;
using Content.Shared.Maps;
using Content.Shared.Nutrition.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._RMC14.Chemistry.Generation;

public sealed partial class RMCReactionFumesSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SmokeSystem _smoke = default!;
    [Dependency] private SpreaderSystem _spreader = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    private static readonly SoundSpecifier BubblesSound = new SoundPathSpecifier("/Audio/Effects/Chemistry/bubbles.ogg");
    private static readonly SoundSpecifier SmokeSound = new SoundPathSpecifier("/Audio/Effects/smoke.ogg");

    private const float SizeToRadius = 0.3f;

    private readonly List<Entity<RMCPendingFumesComponent>> _toRelease = new();

    public override void Update(float frameTime)
    {
        _toRelease.Clear();
        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<RMCPendingFumesComponent>();
        while (query.MoveNext(out var uid, out var pending))
        {
            if (time >= pending.ReleaseAt)
                _toRelease.Add((uid, pending));
        }

        foreach (var ent in _toRelease)
        {
            if (TerminatingOrDeleted(ent))
                continue;

            RemComp<RMCPendingFumesComponent>(ent);
            Release(ent);
        }
    }

    private void Release(Entity<RMCPendingFumesComponent> ent)
    {
        if (IsClosed(ent))
        {
            _popup.PopupEntity($"The lid on {Name(ent)} prevents fumes from spreading around itself.", ent, PopupType.Small);
            return;
        }

        if (TerminatingOrDeleted(ent.Comp.Solution) ||
            !TryComp(ent.Comp.Solution, out SolutionComponent? solutionComp) ||
            solutionComp.Solution.Volume <= FixedPoint2.Zero)
        {
            return;
        }

        var mapCoords = _transform.GetMapCoordinates(ent);
        if (!_map.TryFindGridAt(mapCoords, out var gridUid, out var grid))
            return;

        var coords = _map.MapToGrid(gridUid, mapCoords);
        if (!_map.TryGetTileRef(gridUid, grid, coords, out var tileRef))
            return;

        if (_spreader.RequiresFloorToSpread(ent.Comp.Smoke.Id) && _turf.IsSpace(tileRef))
            return;

        _audio.PlayPvs(BubblesSound, ent);
        _audio.PlayPvs(SmokeSound, ent);

        var smoke = SpawnAttachedTo(ent.Comp.Smoke, coords.SnapToGrid(EntityManager));
        var size = _random.Next(ent.Comp.MinSize, ent.Comp.MaxSize + 1);
        var spread = Math.Max(0, CountTilesInRange(size * SizeToRadius) - 1);
        _smoke.StartSmoke(smoke, solutionComp.Solution.Clone(), ent.Comp.Duration, spread);
    }

    private bool IsClosed(Entity<RMCPendingFumesComponent> ent)
    {
        if (TryComp<RMCReactsUnsafelyComponent>(ent, out var unsafely) && unsafely.Sealed)
            return true;

        return TryComp<OpenableComponent>(ent, out var openable) && !openable.Opened;
    }

    private static int CountTilesInRange(float range)
    {
        var max = (int) MathF.Ceiling(range);
        var count = 0;
        for (var x = -max; x <= max; x++)
        {
            for (var y = -max; y <= max; y++)
            {
                if (CheapPythag(x, y) <= range)
                    count++;
            }
        }

        return count;
    }

    private static float CheapPythag(int dx, int dy)
    {
        dx = Math.Abs(dx);
        dy = Math.Abs(dy);
        return dx >= dy ? dx + 0.5f * dy : dy + 0.5f * dx;
    }
}
