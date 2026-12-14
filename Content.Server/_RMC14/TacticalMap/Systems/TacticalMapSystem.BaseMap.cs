using System.Diagnostics.CodeAnalysis;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.TacticalMap;
using Robust.Shared.CPUJob.JobQueues;
using Robust.Shared.Prototypes;

namespace Content.Server._RMC14.TacticalMap;

public sealed partial class TacticalMapSystem
{
    private readonly record struct BakeArea(TacticalMapTileFlags Flags, bool Exclude);

    private readonly record struct BakeChunk(uint[] Colors, uint[] Flags);

    private readonly List<Vector2i> _chunkRemoveBuffer = new();
    private BakeJob? _bakeJob;

    private void InitializeBaseMap()
    {
        SubscribeLocalEvent<TacticalMapComponent, AreaGridRenderedEvent>(OnAreaGridRendered);
    }

    private void OnAreaGridRendered(Entity<TacticalMapComponent> ent, ref AreaGridRenderedEvent args)
    {
        ent.Comp.BaseDirty = true;
    }

    private void UpdateBaseMaps()
    {
        if (_bakeJob is { Status: not JobStatus.Finished })
            return;

        var query = EntityQueryEnumerator<TacticalMapComponent>();
        while (query.MoveNext(out var comp))
        {
            if (!comp.BaseDirty)
                continue;

            _bakeJob = new BakeJob(this, _jobCancel.Token);
            _jobQueue.EnqueueJob(_bakeJob);
            return;
        }
    }

    // cleared before the bake so a change during it bakes the map again after
    private bool TryStartBake(EntityUid map, [NotNullWhen(true)] out AreaGridComponent? areaGrid)
    {
        areaGrid = null;
        if (!TryComp(map, out TacticalMapComponent? comp) || !comp.BaseDirty)
            return false;

        comp.BaseDirty = false;
        return TryComp(map, out areaGrid);
    }

    private Dictionary<EntProtoId<AreaComponent>, BakeArea> GetBakeAreas(AreaGridComponent areaGrid)
    {
        var areas = new Dictionary<EntProtoId<AreaComponent>, BakeArea>();
        foreach (var (areaId, areaEnt) in areaGrid.AreaEntities)
        {
            if (TryComp(areaEnt, out AreaComponent? area))
                areas[areaId] = new BakeArea(GetAreaFlags(area), area.ExcludeFromTacticalMap);
        }

        return areas;
    }

    private bool TryGetBakeArea(
        AreaGridComponent areaGrid,
        Dictionary<EntProtoId<AreaComponent>, BakeArea> areas,
        Vector2i tile,
        out BakeArea area)
    {
        area = default;
        return _area.TryGetAreaId(areaGrid, tile, out var areaId) && areas.TryGetValue(areaId, out area);
    }

    private void ApplyBake(
        EntityUid mapId,
        Dictionary<Vector2i, BakeChunk> chunks,
        Dictionary<EntProtoId<AreaComponent>, BakeArea> areas,
        bool hasBounds,
        Vector2i min,
        Vector2i max)
    {

        if (TerminatingOrDeleted(mapId) ||
            !TryComp(mapId, out TacticalMapComponent? comp) ||
            !TryComp(mapId, out AreaGridComponent? areaGrid))
        {
            return;
        }

        var changed = false;
        var tick = _timing.CurTick;

        _chunkRemoveBuffer.Clear();
        foreach (var key in comp.Chunks.Keys)
        {
            if (!chunks.ContainsKey(key))
                _chunkRemoveBuffer.Add(key);
        }

        foreach (var key in _chunkRemoveBuffer)
        {
            comp.Chunks.Remove(key);
            changed = true;
        }

        foreach (var (key, data) in chunks)
        {
            if (!comp.Chunks.TryGetValue(key, out var chunk))
            {
                chunk = new TacticalMapChunk();
                comp.Chunks[key] = chunk;
            }
            else if (chunk.Colors.AsSpan().SequenceEqual(data.Colors) && chunk.Flags.AsSpan().SequenceEqual(data.Flags))
            {
                // untouched chunks keep their tick so they stay out of delta states
                continue;
            }

            Array.Copy(data.Colors, chunk.Colors, TacticalMapChunk.TileCount);
            Array.Copy(data.Flags, chunk.Flags, TacticalMapChunk.TileCount);
            chunk.LastUpdate = tick;
            changed = true;
        }

        var labelsChanged = comp.AreaLabels.Count != areaGrid.Labels.Count;
        var labels = new Dictionary<Vector2i, string>(areaGrid.Labels.Count);
        foreach (var (tile, label) in areaGrid.Labels)
        {
            if (!TryGetBakeArea(areaGrid, areas, tile, out var area) || area.Exclude)
                continue;

            labels[tile] = label;
            if (!comp.AreaLabels.TryGetValue(tile, out var existing) || existing != label)
                labelsChanged = true;
        }

        if (labelsChanged || labels.Count != comp.AreaLabels.Count)
        {
            comp.AreaLabels = labels;
            changed = true;
        }

        if (comp.HasBounds != hasBounds || comp.BoundsMin != min || comp.BoundsMax != max)
        {
            comp.HasBounds = hasBounds;
            comp.BoundsMin = min;
            comp.BoundsMax = max;
            changed = true;
        }

        if (changed)
            Dirty(mapId, comp);
    }

    private static TacticalMapTileFlags GetAreaFlags(AreaComponent area)
    {
        var flags = TacticalMapTileFlags.Area;
        if (area.CAS)
            flags |= TacticalMapTileFlags.CAS;
        if (area.MortarFire)
            flags |= TacticalMapTileFlags.MortarFire;
        if (area.MortarPlacement)
            flags |= TacticalMapTileFlags.MortarPlacement;
        if (area.Lasing)
            flags |= TacticalMapTileFlags.Lase;
        if (area.Medevac)
            flags |= TacticalMapTileFlags.Medevac;
        if (area.Paradropping)
            flags |= TacticalMapTileFlags.Paradrop;
        if (area.OB)
            flags |= TacticalMapTileFlags.OrbitalBombard;
        if (area.SupplyDrop)
            flags |= TacticalMapTileFlags.SupplyDrop;
        if (area.Fulton)
            flags |= TacticalMapTileFlags.Fulton;
        if (area.LandingZone)
            flags |= TacticalMapTileFlags.LandingZone;

        return flags;
    }

    // only await the job suspend methods in here, anything else can resume off the main thread
    private sealed class BakeJob(
        TacticalMapSystem system,
        CancellationToken cancellation) : Job<bool>(JobTime, cancellation)
    {
        private const int TilesPerTimeCheck = 64;

        private readonly Dictionary<Vector2i, BakeChunk> _chunks = new();

        protected override async Task<bool> Process()
        {
            foreach (var map in system.GetMaps())
            {
                if (system.TryStartBake(map, out var areaGrid))
                    await BakeMap(map, areaGrid);
            }

            return true;
        }

        private async Task BakeMap(EntityUid map, AreaGridComponent areaGrid)
        {
            var areas = system.GetBakeAreas(areaGrid);

            // copied since the area grid can be rendered again while the job is paused
            var tiles = new List<KeyValuePair<Vector2i, Color>>(areaGrid.Colors);

            _chunks.Clear();
            var hasBounds = false;
            var min = Vector2i.Zero;
            var max = Vector2i.Zero;
            var untilTimeCheck = TilesPerTimeCheck;
            foreach (var (tile, color) in tiles)
            {
                if (--untilTimeCheck <= 0)
                {
                    untilTimeCheck = TilesPerTimeCheck;
                    await SuspendIfOutOfTime();
                }

                // tiles with no area are skipped
                if (!system.TryGetBakeArea(areaGrid, areas, tile, out var area) || area.Exclude)
                    continue;

                var chunkIndex = TacticalMapChunk.ToChunk(tile);
                if (!_chunks.TryGetValue(chunkIndex, out var chunk))
                {
                    chunk = new BakeChunk(new uint[TacticalMapChunk.TileCount], new uint[TacticalMapChunk.TileCount]);
                    _chunks[chunkIndex] = chunk;
                }

                var index = TacticalMapChunk.GetIndex(tile);
                var packed = PackColor(color);

                // 0 means no tile
                chunk.Colors[index] = packed == 0 ? 1u : packed;
                chunk.Flags[index] = (uint) area.Flags;

                if (!hasBounds)
                {
                    min = tile;
                    max = tile;
                    hasBounds = true;
                }
                else
                {
                    min = Vector2i.ComponentMin(min, tile);
                    max = Vector2i.ComponentMax(max, tile);
                }
            }

            await SuspendIfOutOfTime();

            // applied all at once so viewers never get a half baked map
            system.ApplyBake(map, _chunks, areas, hasBounds, min, max);
        }
    }
}
