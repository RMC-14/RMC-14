using System.Numerics;
using Content.Server._RMC14.Rules.DistressSignal;
using Content.Server.Decals;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Projectiles;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Storage.Containers;
using Content.Shared.Decals;
using Robust.Server.Physics;
using Robust.Shared.EntitySerialization.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._RMC14.MapInsert;

public sealed partial class MapInsertSystem : EntitySystem
{
    [Dependency] private AreaSystem _areas = default!;
    [Dependency] private ChunkEntitySystem _chunkEntities = default!;
    [Dependency] private IComponentFactory _compFactory = default!;
    [Dependency] private DecalSystem _decals = default!;
    [Dependency] private GridFixtureSystem _fixture = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MapLoaderSystem _mapLoader = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CMDistressSignalRuleSystem _distressSignal = default!;

    private float _mergeOffset = 999f;

    private readonly HashSet<EntityUid> _lookupEnts = new();
    private readonly HashSet<EntityUid> _immuneEnts = new();

    public string SelectMapScenario(List<RMCNightmareScenario> scenarioList)
    {
        if (scenarioList.Count <= 0)
        {
            return string.Empty;
        }

        var randomProbability = _random.NextFloat();
        var cumulativeProbability = 0f;

        foreach (var scenario in scenarioList)
        {
            cumulativeProbability += scenario.ScenarioProbability;
            if (cumulativeProbability >= randomProbability)
            {
                return scenario.ScenarioName;
            }
        }

        return string.Empty;
    }

    public void ProcessMapInsert(Entity<MapInsertComponent> ent, bool forceSpawn = false)
    {
        if (_net.IsClient)
            return;

        if (ent.Comp.Variations.Count <= 0)
        {
            QueueDel(ent);
            return;
        }

        var randomProbability = _random.NextFloat();
        var cumulativeProbability = 0f;
        ResPath spawn = default;
        Vector2 spawnOffset = default;
        foreach (var variation in ent.Comp.Variations)
        {
            cumulativeProbability += variation.Probability;
            if (!forceSpawn &&
                ((variation.NightmareScenario != _distressSignal.ActiveNightmareScenario) &&
                 !string.IsNullOrEmpty(variation.NightmareScenario) || //only allows either inserts with the correct scenario or no scenario to spawn
                 cumulativeProbability < randomProbability))
                continue;
            spawn = variation.Spawn;
            spawnOffset = variation.Offset;
            break;
        }

        if (spawn == default)
        {
            QueueDel(ent);
            return;
        }

        var xform = Transform(ent);
        if (xform.GridUid is not { } mainGrid)
            return;
        var coordinates = _transform.GetMapCoordinates(ent, xform).Offset(new Vector2(-0.5f, -0.5f));
        coordinates = coordinates.Offset(spawnOffset);
        var coordinatesi = new Vector2i((int)coordinates.X, (int)coordinates.Y);

        // _mergeOfset is needed to make sure the grid isn't overlapping the destination, otherwise merge causes issues
        if (!_mapLoader.TryLoadGrid(xform.MapID, spawn, out var grid, offset: coordinatesi + new Vector2(_mergeOffset)))
            return;
        var insertGrid = grid.Value;

        //Replace areas
        if (ent.Comp.ReplaceAreas)
        {
            if (TryComp(mainGrid, out AreaGridComponent? mainAreaGrid)
                && TryComp(insertGrid, out AreaGridComponent? insertAreaGrid))
            {
                foreach (var (position, protoId) in insertAreaGrid.Areas)
                {
                    if (!_prototypes.TryIndex(protoId, out var proto))
                        continue;

                    if (!proto.TryComp(out AreaComponent? areaComp, _compFactory))
                        continue;

                    _areas.ReplaceArea(mainAreaGrid, coordinatesi + position, protoId);
                }
            }
        }

        var decalBounds = ent.Comp.ClearDecals ? new List<Box2>() : null;
        MapInsertSmimsh(insertGrid, ent.Comp.ClearEntities, decalBounds);

        // Need delay to allow physics to settle, otherwise entities get pushed around
        Timer.Spawn(TimeSpan.FromMilliseconds(50), () => MergeMapInsert(mainGrid, insertGrid, coordinatesi, decalBounds));

        QueueDel(ent);
    }

    private void MergeMapInsert(EntityUid mainGrid, EntityUid insertGrid, Vector2i offset, List<Box2>? decalBounds)
    {
        if (!TryComp(mainGrid, out MapGridComponent? destination) || !TryComp(insertGrid, out MapGridComponent? source))
            return;

        // Merge copies the tiles to the destination and deletes the insert grid.
        var decals = new List<Decal>();
        foreach (var chunk in _chunkEntities.GetChunks(insertGrid))
        {
            if (TryComp(chunk.Owner, out DecalChunkComponent? decalChunk))
                decals.AddRange(decalChunk.Decals.Values);
        }

        // Another insert can place decals here before this one merges.
        if (decalBounds != null)
        {
            foreach (var bounds in decalBounds)
            {
                var mainGridDecals = _decals.GetDecalsIntersecting(mainGrid, bounds);
                foreach (var decal in mainGridDecals)
                {
                    _decals.RemoveDecal(mainGrid, decal.Index);
                }
            }
        }

        _fixture.Merge(mainGrid, insertGrid, offset, Angle.Zero, destination, source);
        foreach (var decal in decals)
        {
            var position = decal.Coordinates + offset;
            _decals.TryAddDecal(decal.WithCoordinates(position), new EntityCoordinates(mainGrid, position), out _);
        }

        _areas.RefreshMinimap(mainGrid);
    }

    private void MapInsertSmimsh(EntityUid uid, bool clearEntities, List<Box2>? decalBounds, FixturesComponent? manager = null, MapGridComponent? grid = null, TransformComponent? xform = null)
    {
        // This code is based on the Smimsh function for shuttle ftl, but we need some tweaks for our use-case
        if (!clearEntities && decalBounds == null)
            return;

        if (!Resolve(uid, ref manager, ref grid, ref xform) || xform.MapUid == null)
            return;

        // Flatten anything not parented to a grid.
        var transform = _physics.GetRelativePhysicsTransform((uid, xform), xform.MapUid.Value);

        foreach (var fixture in manager.Fixtures.Values)
        {
            if (!fixture.Hard)
                continue;

            var aabb = fixture.Shape.ComputeAABB(transform, 0);

            aabb = aabb.Enlarged(-0.05f);
            aabb = aabb.Translated(new Vector2(-_mergeOffset));

            //Decals spawn based on bottom left corner
            //To test for centers of decals we have shift the aabb down and to the left half a tile
            decalBounds?.Add(aabb.Translated(new Vector2(-0.5f)));

            // Clear all entities on map in insert area
            if (clearEntities)
            {
                _lookupEnts.Clear();
                _immuneEnts.Clear();
                // TODO RMC14: Ideally we'd query first BEFORE moving grid but needs adjustments above.
                _lookup.GetLocalEntitiesIntersecting(xform.MapUid.Value, aabb, _lookupEnts, flags: LookupFlags.Uncontained);

                foreach (var ent in _lookupEnts)
                {
                    if (ent == uid || _immuneEnts.Contains(ent))
                        continue;

                    // If it's on our grid ignore it.
                    if (!TryComp(ent, out TransformComponent? childXform) || childXform.GridUid == uid)
                        continue;

                    if (HasComp<AreaComponent>(ent))
                        continue;

                    //Clear containers
                    RemComp<SpawnOnTerminateComponent>(ent);
                    RemComp<RMCContainerEmptyOnDestructionComponent>(ent);
                    QueueDel(ent);
                }
            }
        }
    }
}
