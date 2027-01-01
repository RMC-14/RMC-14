using Content.Client.Gameplay;
using Content.Client.UserInterface.Systems.Actions;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Line;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Projectiles;
using Content.Shared._RMC14.Smoke;
using Content.Shared._RMC14.Xenonids.Abduct;
using Content.Shared._RMC14.Xenonids.AcidMine;
using Content.Shared._RMC14.Xenonids.Bombard;
using Content.Shared._RMC14.Xenonids.Burrow;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Construction.Tunnel;
using Content.Shared._RMC14.Xenonids.DeployTraps;
using Content.Shared._RMC14.Xenonids.Fruit.Components;
using Content.Shared._RMC14.Xenonids.Pierce;
using Content.Shared._RMC14.Xenonids.ResinSurge;
using Content.Shared._RMC14.Xenonids.Spray;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared.Actions.Components;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Tag;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Content.Shared._RMC14.Xenonids.ScissorCut;
using Robust.Shared.Utility;
using Content.Shared._RMC14.Xenonids.HighGallop;
using Content.Shared._RMC14.Xenonids.Tail_Lash;
using Content.Shared._RMC14.Xenonids.Flurry;
using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Headbutt;
using Content.Shared._RMC14.Xenonids.Charge;
using Content.Shared._RMC14.Xenonids.ForTheHive;
using Content.Shared._RMC14.Xenonids.Energy;

namespace Content.Client._RMC14.Xenonids.Targeting;

public sealed class XenoAbilityPreviewOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV | OverlaySpace.WorldSpace;

    private static readonly Color SprayOutlineColor = new Color(0.44f, 0.76f, 0.2f);
    private static readonly Color AbductOutlineColor = new Color(1f, 0.67f, 0.28f);
    private static readonly Color PierceOutlineColor = new Color(1f, 0.15f, 0.1f);
    private static readonly Color BombardFallbackColor = new Color(0.98f, 0.74f, 0.25f);
    private static readonly Color BurrowOutlineColor = new Color(0.95f, 0.85f, 0.2f);
    private static readonly Color ResinSurgeOutlineColor = new Color(0.34f, 0.87f, 0.57f);
    private static readonly Color InvalidOutlineColor = new Color(0.95f, 0.24f, 0.24f);
    private static readonly Color BlockerOutlineColor = new Color(0.65f, 0.65f, 0.65f);
    private static readonly Color AcidMineOutlineColor = new Color(0.6f, 0.9f, 0.2f);
    private static readonly Color DeployTrapsOutlineColor = new Color(0.8f, 0.6f, 0.2f);
    private static readonly Color ScissorsOutlineColor = new Color(1f, 0f, 0f);
    private static readonly Color HighGallopOutlineColor = new Color(0.5f, 0f, 0.5f);
    private static readonly Color TailLashOutlineColor = new Color(0.8f, 0.67f, 0.28f);
    private static readonly Color FlurryOutlineColor = new Color(1f, 0f, 0f);
    private static readonly Color TunnelAllowedFillColor = Color.Green.WithAlpha(0.25f);
    private static readonly Color TunnelAllowedOutlineColor = Color.Green.WithAlpha(0.5f);
    private static readonly Color LeapOutlineColor = new Color(1f, 0.5f, 0f);
    private static readonly Color ChargeOutlineColor = new Color(0.18f, 0.42f, 1f);
    private static readonly Color HeadbuttOutlineColor = new Color(0.18f, 0.75f, 1f);
    private static readonly Color ForTheHiveAcidOutlineColor = new Color(0.6f, 0.8f, 0f);
    private static readonly Color ForTheHiveBurnOutlineColor = new Color(0.3f, 0.7f, 0f);

    private static readonly ProtoId<TagPrototype> AirlockTag = "Airlock";
    private static readonly ProtoId<TagPrototype> StructureTag = "Structure";

    private const float OutlineAlpha = 0.8f;
    private const float OutlineThickness = 0.1f;
    private const int BombardDefaultRadius = 3;

    private readonly IInputManager _input;
    private readonly IEyeManager _eye;
    private readonly IPlayerManager _player;
    private readonly IUserInterfaceManager _ui;
    private readonly IConfigurationManager _config;
    private readonly IPrototypeManager _prototypes;
    private readonly IComponentFactory _componentFactory;
    private readonly IStateManager _stateManager;
    private readonly AreaSystem _area;
    private readonly LineSystem _line;
    private readonly SharedMapSystem _mapSystem;
    private readonly SharedPhysicsSystem _physics;
    private readonly SharedTransformSystem _transform;
    private readonly SpriteSystem _sprite;
    private readonly TagSystem _tags;
    private readonly TurfSystem _turf;
    private readonly SharedXenoForTheHiveSystem _forTheHive;
    private readonly EntityQuery<ActionsComponent> _actionsQ;
    private readonly EntityQuery<AlmayerComponent> _almayerQ;
    private readonly EntityQuery<BlockXenoConstructionComponent> _blockXenoConstructionQ;
    private readonly EntityQuery<TargetActionComponent> _targetActionQ;
    private readonly EntityQuery<WorldTargetActionComponent> _worldTargetQ;
    private readonly EntityQuery<XenoSprayAcidComponent> _sprayQ;
    private readonly EntityQuery<XenoBombardComponent> _bombardQ;
    private readonly EntityQuery<XenoBurrowComponent> _burrowQ;
    private readonly EntityQuery<XenoAcidMineComponent> _acidMineQ;
    private readonly EntityQuery<XenoDeployTrapsComponent> _deployTrapsQ;
    private readonly EntityQuery<XenoResinSurgeComponent> _resinSurgeQ;
    private readonly EntityQuery<ResinSurgeReinforcableComponent> _reinforcableQ;
    private readonly EntityQuery<XenoFruitComponent> _fruitQ;
    private readonly EntityQuery<XenoWeedsComponent> _weedsQ;
    private readonly EntityQuery<XenoAbductComponent> _abductQ;
    private readonly EntityQuery<XenoPierceComponent> _pierceQ;
    private readonly EntityQuery<XenoScissorCutComponent> _scissorsQ;
    private readonly EntityQuery<XenoHighGallopComponent> _highGallopQ;
    private readonly EntityQuery<XenoTailLashComponent> _tailLashQ;
    private readonly EntityQuery<XenoFlurryComponent> _flurryQ;
    private readonly EntityQuery<XenoLeapComponent> _leapQ;
    private readonly EntityQuery<XenoChargeComponent> _chargeQ;
    private readonly EntityQuery<XenoEnergyComponent> _energyQ;
    private readonly EntityQuery<ForTheHiveComponent> _forTheHiveQ;
    private readonly EntityQuery<TransformComponent> _xformQ;

    private Box2Rotated? _lastWorldBounds;
    private readonly HashSet<Vector2i> _tunnleableTileCache = [];

    public XenoAbilityPreviewOverlay(IEntityManager ents)
    {
        _input = IoCManager.Resolve<IInputManager>();
        _eye = IoCManager.Resolve<IEyeManager>();
        _player = IoCManager.Resolve<IPlayerManager>();
        _ui = IoCManager.Resolve<IUserInterfaceManager>();
        _config = IoCManager.Resolve<IConfigurationManager>();
        _prototypes = IoCManager.Resolve<IPrototypeManager>();
        _componentFactory = IoCManager.Resolve<IComponentFactory>();
        _stateManager = IoCManager.Resolve<IStateManager>();
        _area = ents.System<AreaSystem>();
        _line = ents.System<LineSystem>();
        _mapSystem = ents.System<SharedMapSystem>();
        _physics = ents.System<SharedPhysicsSystem>();
        _sprite = ents.System<SpriteSystem>();
        _tags = ents.System<TagSystem>();
        _transform = ents.System<SharedTransformSystem>();
        _turf = ents.System<TurfSystem>();
        _forTheHive = ents.System<SharedXenoForTheHiveSystem>();
        _actionsQ = ents.GetEntityQuery<ActionsComponent>();
        _almayerQ = ents.GetEntityQuery<AlmayerComponent>();
        _blockXenoConstructionQ = ents.GetEntityQuery<BlockXenoConstructionComponent>();
        _targetActionQ = ents.GetEntityQuery<TargetActionComponent>();
        _worldTargetQ = ents.GetEntityQuery<WorldTargetActionComponent>();
        _sprayQ = ents.GetEntityQuery<XenoSprayAcidComponent>();
        _bombardQ = ents.GetEntityQuery<XenoBombardComponent>();
        _burrowQ = ents.GetEntityQuery<XenoBurrowComponent>();
        _acidMineQ = ents.GetEntityQuery<XenoAcidMineComponent>();
        _deployTrapsQ = ents.GetEntityQuery<XenoDeployTrapsComponent>();
        _resinSurgeQ = ents.GetEntityQuery<XenoResinSurgeComponent>();
        _reinforcableQ = ents.GetEntityQuery<ResinSurgeReinforcableComponent>();
        _fruitQ = ents.GetEntityQuery<XenoFruitComponent>();
        _weedsQ = ents.GetEntityQuery<XenoWeedsComponent>();
        _abductQ = ents.GetEntityQuery<XenoAbductComponent>();
        _pierceQ = ents.GetEntityQuery<XenoPierceComponent>();
        _scissorsQ = ents.GetEntityQuery<XenoScissorCutComponent>();
        _highGallopQ = ents.GetEntityQuery<XenoHighGallopComponent>();
        _tailLashQ = ents.GetEntityQuery<XenoTailLashComponent>();
        _flurryQ = ents.GetEntityQuery<XenoFlurryComponent>();
        _leapQ = ents.GetEntityQuery<XenoLeapComponent>();
        _chargeQ = ents.GetEntityQuery<XenoChargeComponent>();
        _energyQ = ents.GetEntityQuery<XenoEnergyComponent>();
        _forTheHiveQ = ents.GetEntityQuery<ForTheHiveComponent>();
        _xformQ = ents.GetEntityQuery<TransformComponent>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_config.GetCVar(RMCCVars.RMCXenoAbilityPreviews))
            return;

        var player = _player.LocalEntity;
        if (player == null)
            return;

        if (!_xformQ.TryComp(player.Value, out var xform))
            return;

        var actionController = _ui.GetUIController<ActionUIController>();
        var originMap = _transform.GetMapCoordinates(player.Value, xform: xform);
        float? burrowRange = null;
        if (_burrowQ.TryComp(player.Value, out var burrow) &&
            IsBurrowed(burrow) &&
            args.Space == OverlaySpace.WorldSpace)
        {
            burrowRange = GetBurrowRange(player.Value, burrow, actionController.SelectingTargetFor);
            DrawBurrowRange(args, originMap, xform.Coordinates, burrowRange.Value);
        }

        if (actionController.SelectingTargetFor is not { } action)
            return;

        var mousePos = _eye.PixelToMap(_input.MouseScreenPosition);
        if (mousePos.MapId == MapId.Nullspace)
            return;

        if (originMap.MapId != mousePos.MapId)
            return;

        if (!_worldTargetQ.TryComp(action, out var worldTarget) || worldTarget.Event == null)
            return;

        if (args.Space == OverlaySpace.WorldSpace)
        {
            if (worldTarget.Event is not XenoBurrowActionEvent ||
                !_burrowQ.TryComp(player.Value, out burrow) ||
                !IsBurrowed(burrow))
            {
                return;
            }

            burrowRange ??= GetBurrowRange(player.Value, burrow, action);
            DrawBurrowTarget(args, originMap, mousePos, burrowRange.Value);
            return;
        }

        if (args.Space != OverlaySpace.WorldSpaceBelowFOV)
            return;

        switch (worldTarget.Event)
        {
            case XenoSprayAcidActionEvent:
                if (!_sprayQ.TryComp(player.Value, out var spray))
                    return;

                DrawSpray(args, player.Value, xform, originMap, mousePos, spray);
                break;
            case XenoBombardActionEvent:
                if (!_bombardQ.TryComp(player.Value, out var bombard))
                    return;

                DrawBombard(args, player.Value, xform, originMap, mousePos, bombard);
                break;
            case XenoResinSurgeActionEvent:
                if (!_resinSurgeQ.TryComp(player.Value, out var resinSurge))
                    return;

                DrawResinSurge(args, originMap, mousePos, resinSurge);
                break;
            case XenoAcidMineActionEvent:
                if (!_acidMineQ.TryComp(player.Value, out var acidMine))
                    return;

                if (!TryGetTileIndices(mousePos, out var acidMineTile))
                    return;

                DrawAcidMineSquare(args.WorldHandle, originMap, acidMineTile, acidMine.AcidMineRadius, acidMine.Range);
                break;
            case XenoDeployTrapsActionEvent:
                if (!_deployTrapsQ.TryComp(player.Value, out var deployTraps))
                    return;
                DrawDeployTraps(args, originMap, mousePos, deployTraps, DeployTrapsOutlineColor.WithAlpha(OutlineAlpha));
                break;

            case XenoAbductActionEvent:
                if (!_abductQ.TryComp(player.Value, out var abduct))
                    return;
                DrawAbduct(args, player.Value, xform, originMap, mousePos, abduct);
                break;

            case XenoPierceActionEvent:
                if (!_pierceQ.TryComp(player.Value, out var pierce))
                    return;
                DrawPierce(args, player.Value, xform, originMap, mousePos, pierce);
                break;

            case XenoScissorCutActionEvent:
                if (!_scissorsQ.TryComp(player.Value, out var scissors))
                    return;
                DrawScissors(args, player.Value, xform, originMap, mousePos, scissors);
                break;

            case XenoHighGallopActionEvent:
                if (!_highGallopQ.TryComp(player.Value, out var highGallop))
                    return;
                DrawHighGallop(args, player.Value, xform, originMap, mousePos, highGallop);
                break;

            case XenoTailLashActionEvent:
                if (!_tailLashQ.TryComp(player.Value, out var tailLash))
                    return;
                DrawTailLash(args, player.Value, xform, originMap, mousePos, tailLash);
                break;

            case XenoFlurryActionEvent:
                if (!_flurryQ.TryComp(player.Value, out var flurry))
                    return;
                DrawFlurry(args, player.Value, xform, originMap, mousePos, flurry);
                break;

            case XenoChargeActionEvent chargeEvent:
                if (!_chargeQ.TryComp(player.Value, out var charge))
                    return;
                DrawCharge(args, player.Value, xform, originMap, mousePos, charge);
                break;

            case XenoLeapActionEvent leapEvent:
                if (!_leapQ.TryComp(player.Value, out var leap))
                    return;
                DrawLeap(args, player.Value, xform, originMap, mousePos, leap);
                break;

            case XenoDigTunnelActionEvent tunnelEvent:
                DrawTunnelableTiles(args, originMap, tunnelEvent);
                break;

            case XenoForTheHiveActionEvent forTheHiveEvent:
                if (!_energyQ.TryComp(player.Value, out var energy) || !_forTheHiveQ.TryComp(player.Value, out var forTheHive))
                    return;
                DrawForTheHiveRange(args, player.Value, xform, originMap, mousePos, energy, forTheHive);
                break;
        }
    }

    private void DrawResinSurge(
        in OverlayDrawArgs args,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoResinSurgeComponent resinSurge)
    {
        var range = resinSurge.Range;
        if (range <= 0)
            return;

        if (!TryGetTileIndices(mousePos, out var targetTile))
            return;

        var targetCenter = _mapSystem.GridTileToWorld(targetTile.GridUid, targetTile.Grid, targetTile.Indices);
        var valid = (targetCenter.Position - originMap.Position).LengthSquared() <= range * range;
        var color = (valid ? ResinSurgeOutlineColor : InvalidOutlineColor).WithAlpha(OutlineAlpha);

        if (TryGetResinSurgeDirectTarget(mousePos, out var directTargetTile))
        {
            DrawTileMarker(args.WorldHandle, directTargetTile, color);
            return;
        }

        DrawResinSurgeSquare(args.WorldHandle, originMap, targetTile, resinSurge.StickyResinRadius);
    }

    private void DrawSpray(
        in OverlayDrawArgs args,
        EntityUid player,
        TransformComponent xform,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoSprayAcidComponent spray)
    {
        var direction = mousePos.Position - originMap.Position;
        if (direction.Length() > spray.Range)
            mousePos = originMap.Offset(direction.Normalized() * spray.Range);

        var color = SprayOutlineColor.WithAlpha(OutlineAlpha);
        DrawLinePreview(args, player, xform.Coordinates, mousePos, spray.Range, color);
    }

    private void DrawSquareAoE(
        in OverlayDrawArgs args,
        MapCoordinates mousePos,
        float radius,
        Color color)
    {
        if (!_mapSystem.TryFindGridAt(mousePos, out var gridUid, out var grid))
            return;

        var center = _mapSystem.CoordinatesToTile(gridUid, grid, mousePos);
        var tileRadius = (int)MathF.Ceiling(radius);
        var tiles = new HashSet<Vector2i>();
        for (var x = -tileRadius; x <= tileRadius; x++)
        {
            for (var y = -tileRadius; y <= tileRadius; y++)
            {
                tiles.Add(center + new Vector2i(x, y));
            }
        }

        DrawTileBorder(args.WorldHandle, gridUid, grid, tiles, color);
    }

    private void DrawDeployTraps(
        in OverlayDrawArgs args,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoDeployTrapsComponent deployTraps,
        Color color)
    {
        if (!_mapSystem.TryFindGridAt(mousePos, out var gridUid, out var grid))
            return;

        var centerTile = _mapSystem.CoordinatesToTile(gridUid, grid, mousePos);
        var snappedPos = _mapSystem.GridTileToWorld(gridUid, grid, centerTile).Position;

        var direction = (snappedPos - originMap.Position);
        if (direction.LengthSquared() <= 0f)
            return;

        direction = direction.Normalized();
        var ortho = new Vector2(-direction.Y, direction.X);

        // Convert the orthogonal world vector to a tile-space step
        // by seeing which tile neighbour it points most toward
        var orthoTile = new Vector2i(
            (int)MathF.Round(ortho.X),
            (int)MathF.Round(ortho.Y)
        );

        if (orthoTile == Vector2i.Zero)
            orthoTile = new Vector2i(1, 0);

        var radius = (int)deployTraps.DeployTrapsRadius;
        var rangeSquared = deployTraps.Range * deployTraps.Range;
        var validTiles = new HashSet<Vector2i>();
        var invalidTiles = new HashSet<Vector2i>();
        for (var i = -radius; i <= radius; i++)
        {
            var tile = centerTile + orthoTile * i;
            var tileCenter = _mapSystem.GridTileToWorld(gridUid, grid, tile);
            if ((tileCenter.Position - originMap.Position).LengthSquared() <= rangeSquared)
                validTiles.Add(tile);
            else
                invalidTiles.Add(tile);
        }

        DrawTileBorder(args.WorldHandle, gridUid, grid, validTiles, color);
        DrawTileBorder(args.WorldHandle, gridUid, grid, invalidTiles, InvalidOutlineColor.WithAlpha(OutlineAlpha));
    }

    private void DrawAbduct(
        in OverlayDrawArgs args,
        EntityUid player,
        TransformComponent xform,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoAbductComponent abduct)
    {
        var direction = mousePos.Position - originMap.Position;
        if (direction.Length() > abduct.Range)
            mousePos = originMap.Offset(direction.Normalized() * abduct.Range);

        var color = AbductOutlineColor.WithAlpha(OutlineAlpha);
        DrawLinePreview(args, player, xform.Coordinates, mousePos, abduct.Range, color);
    }

    private void DrawPierce(
        in OverlayDrawArgs args,
        EntityUid player,
        TransformComponent xform,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoPierceComponent pierce)
    {
        var direction = mousePos.Position - originMap.Position;
        if (direction.Length() > pierce.Range)
            mousePos = originMap.Offset(direction.Normalized() * (int)pierce.Range);

        var color = PierceOutlineColor.WithAlpha(OutlineAlpha);
        DrawLinePreview(args, player, xform.Coordinates, mousePos, (int)pierce.Range, color, ignoreCades: true);
    }

    private void DrawBombard(
        in OverlayDrawArgs args,
        EntityUid player,
        TransformComponent xform,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoBombardComponent bombard)
    {
        var direction = mousePos.Position - originMap.Position;
        if (direction.Length() > bombard.Range)
            mousePos = originMap.Offset(direction.Normalized() * bombard.Range);

        var radius = GetBombardRadius(bombard.Projectile);
        var baseColor = GetBombardColor(bombard.Projectile);
        var color = baseColor.WithAlpha(OutlineAlpha);

        var impact = mousePos;
        var collisionMask = GetProjectileCollisionMask(bombard.Projectile);
        if (TryGetProjectileImpact(originMap, mousePos, collisionMask, player, out var hitEntity, out var hitCoordinates))
        {
            impact = hitCoordinates;
        }

        impact = AdjustProjectileImpact(bombard.Projectile, originMap, impact);

        var toCoordinates = _transform.ToCoordinates(player, impact);
        if (hitEntity != null && TryGetEntityTile(hitEntity.Value, out var blockerInfo))
        {
            DrawTileMarker(args.WorldHandle, blockerInfo, BlockerOutlineColor.WithAlpha(OutlineAlpha));
        }

        if (!_mapSystem.TryFindGridAt(impact, out var gridUid, out var grid))
        {
            args.WorldHandle.DrawCircle(impact.Position, radius, color, false);
            return;
        }

        var center = _mapSystem.CoordinatesToTile(gridUid, grid, impact);
        var aoeTiles = new HashSet<Vector2i>();
        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                if (new Vector2(x, y).Length() > radius)
                    continue;

                aoeTiles.Add(center + new Vector2i(x, y));
            }
        }

        DrawTileBorder(args.WorldHandle, gridUid, grid, aoeTiles, color);
    }

    private void DrawTunnelableTiles(in OverlayDrawArgs args, MapCoordinates originMap, XenoDigTunnelActionEvent tunnelEvent)
    {
        if (!_mapSystem.TryFindGridAt(originMap, out var gridUid, out var grid))
            return;

        bool updateTileCache;
        // If `_lastWorldBounds` hasn't been set yet or the screen's rotation has changed, update the tile cache.
        if (_lastWorldBounds is not { } lastWorldBounds ||
            lastWorldBounds.Rotation.GetCardinalDir() != args.WorldBounds.Rotation.GetCardinalDir())
        {
            updateTileCache = true;
        }
        // Otherwise, only update if the screen has moved more than a quarter tile in any direction.
        else
        {
            var quarterTile = grid.TileSize / 4;
            var diff = System.Numerics.Vector4.Abs(lastWorldBounds.Box.AsVector4 - args.WorldBounds.Box.AsVector4);

            updateTileCache = diff.X > quarterTile || diff.Y > quarterTile || diff.Z > quarterTile || diff.W > quarterTile;
        }

        if (updateTileCache)
        {
            _tunnleableTileCache.Clear();
            _lastWorldBounds = args.WorldBounds;

            if (_almayerQ.HasComp(gridUid))
                return;

            foreach (var tile in _mapSystem.GetTilesIntersecting(gridUid, grid, args.WorldBounds))
            {
                if (!_turf.GetContentTileDefinition(tile).CanPlaceTunnel)
                    continue;

                if (!_area.TryGetArea((gridUid, grid), tile.GridIndices, out var area, out _))
                    continue;
                if (area.Value.Comp.NoTunnel)
                    continue;

                if (_turf.IsTileBlocked(tile, CollisionGroup.Impassable | CollisionGroup.MidImpassable | CollisionGroup.HighImpassable))
                    continue;
                if (_mapSystem.GetAnchoredEntities(gridUid, grid, tile.GridIndices)
                    .Any(e => _blockXenoConstructionQ.HasComp(e) || _tags.HasAnyTag(e, AirlockTag, StructureTag)))
                {
                    continue;
                }

                _tunnleableTileCache.Add(tile.GridIndices);
            }
        }

        // Filled and outlined overlay for all tunnelable tiles.
        DrawTileFilled(args.WorldHandle, gridUid, grid, _tunnleableTileCache, TunnelAllowedFillColor);
        DrawTileBorder(args.WorldHandle, gridUid, grid, _tunnleableTileCache, TunnelAllowedOutlineColor);

        // Little "ghost" tunnel sprite on the tile that it will be placed.
        if (TryGetTileIndices(originMap, out var playerTile) && _tunnleableTileCache.Contains(playerTile.Indices))
        {
            var spritePosition = _mapSystem.TileToVector((gridUid, grid), playerTile.Indices);
            var tunnelSprite = _sprite.GetPrototypeIcon(tunnelEvent.Prototype).TextureFor(Direction.South);

            args.WorldHandle.DrawTexture(tunnelSprite, spritePosition, new Color(0f, 0f, 0f, 0.5f));
        }
    }

    private void DrawBurrowRange(
        in OverlayDrawArgs args,
        MapCoordinates originMap,
        EntityCoordinates position,
        float range)
    {
        if (range <= 0f)
            return;

        var color = BurrowOutlineColor.WithAlpha(OutlineAlpha);
        if (!_mapSystem.TryFindGridAt(originMap, out _, out _))
            return;
        DrawBorderFromCircleRadius(args, position.Position, range, color);
    }

    private void DrawTileRange(
        in OverlayDrawArgs args,
        MapCoordinates originMap,
        float range,
        Color color)
    {
        if (!_mapSystem.TryFindGridAt(originMap, out var gridUid, out var grid))
            return;

        var center = _mapSystem.CoordinatesToTile(gridUid, grid, originMap);
        var tileSize = grid.TileSize;
        var maxTiles = (int)MathF.Ceiling(range / tileSize);
        var tiles = new HashSet<Vector2i>();
        for (var x = -maxTiles; x <= maxTiles; x++)
        {
            for (var y = -maxTiles; y <= maxTiles; y++)
            {
                var distance = new Vector2(x * tileSize, y * tileSize).Length();
                if (distance > range)
                    continue;

                tiles.Add(center + new Vector2i(x, y));
            }
        }

        DrawTileBorder(args.WorldHandle, gridUid, grid, tiles, color);
    }

    private void DrawBurrowTarget(
        in OverlayDrawArgs args,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        float range)
    {
        if (range <= 0f)
            return;

        var direction = mousePos.Position - originMap.Position;
        if (direction.Length() > range)
            mousePos = originMap.Offset(direction.Normalized() * range);

        var color = BurrowOutlineColor.WithAlpha(OutlineAlpha);
        DrawLandingCircle(args, mousePos, 0.5f, color);
    }

    private static bool IsBurrowed(XenoBurrowComponent burrow)
    {
        return burrow.Active || burrow.Tunneling || burrow.ForcedUnburrowAt != null;
    }

    private float GetBurrowRange(EntityUid player, XenoBurrowComponent burrow, EntityUid? selectedAction)
    {
        var maxRange = burrow.MaxTunnelingDistance;
        float? actionRange = null;

        if (selectedAction != null && TryGetBurrowActionRange(selectedAction.Value, out var selectedRange))
        {
            actionRange = selectedRange;
        }
        else if (_actionsQ.TryComp(player, out var actions))
        {
            foreach (var action in actions.Actions)
            {
                if (!TryGetBurrowActionRange(action, out var range))
                    continue;

                actionRange = range;
                break;
            }
        }

        if (actionRange != null)
            maxRange = Math.Min(maxRange, actionRange.Value);

        return maxRange;
    }

    private bool TryGetBurrowActionRange(EntityUid action, out float range)
    {
        range = default;
        if (!_worldTargetQ.TryComp(action, out var worldTarget) || worldTarget.Event is not XenoBurrowActionEvent)
            return false;

        if (!_targetActionQ.TryComp(action, out var targetAction))
            return false;

        range = targetAction.Range;
        return true;
    }

    private void DrawScissors(
        in OverlayDrawArgs args,
        EntityUid player,
        TransformComponent xform,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoScissorCutComponent scissors)
    {
        var direction = (mousePos.Position - originMap.Position).ToAngle() - Angle.FromDegrees(90);

        var color = ScissorsOutlineColor.WithAlpha(OutlineAlpha);
        var box2 = Box2.CenteredAround(xform.Coordinates.Position, new(1, scissors.Range)).Translated(new(0, (scissors.Range / 2) + 0.5f));
        var rot = new Box2Rotated(box2, direction, xform.Coordinates.Position);
        DrawBorderFromBox2Rotated(args, rot, color);
    }

    private void DrawHighGallop(
        in OverlayDrawArgs args,
        EntityUid player,
        TransformComponent xform,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoHighGallopComponent gallop)
    {
        var direction = (mousePos.Position - originMap.Position).ToAngle() - Angle.FromDegrees(90);

        var color = HighGallopOutlineColor.WithAlpha(OutlineAlpha);
        var box2 = Box2.CenteredAround(xform.Coordinates.Position, new(gallop.Width, gallop.Height)).Translated(new(0, (gallop.Height / 2) + 0.5f));
        var rot = new Box2Rotated(box2, direction, xform.Coordinates.Position);
        DrawBorderFromBox2Rotated(args, rot, color);
    }

    private void DrawTailLash(
        in OverlayDrawArgs args,
        EntityUid player,
        TransformComponent xform,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoTailLashComponent lash)
    {
        var direction = (mousePos.Position - originMap.Position).ToAngle() - Angle.FromDegrees(90);

        var color = TailLashOutlineColor.WithAlpha(OutlineAlpha);
        var box2 = Box2.CenteredAround(xform.Coordinates.Position, new(lash.Width, lash.Height)).Translated(new(0, (lash.Height / 2) + 0.5f));
        var rot = new Box2Rotated(box2, direction, xform.Coordinates.Position);
        DrawBorderFromBox2Rotated(args, rot, color);
    }

    private void DrawFlurry(
        in OverlayDrawArgs args,
        EntityUid player,
        TransformComponent xform,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoFlurryComponent flurry)
    {
        var direction = (mousePos.Position - originMap.Position).ToAngle() - Angle.FromDegrees(90);

        var color = FlurryOutlineColor.WithAlpha(OutlineAlpha);
        var box2 = Box2.CenteredAround(xform.Coordinates.Position, new(flurry.Range, 1)).Translated(new(0, 1f));
        var rot = new Box2Rotated(box2, direction, xform.Coordinates.Position);
        DrawBorderFromBox2Rotated(args, rot, color);
    }

    private void DrawLeap(
        in OverlayDrawArgs args,
        EntityUid player,
        TransformComponent xform,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoLeapComponent leap)
    {
        var color = LeapOutlineColor.WithAlpha(OutlineAlpha);
        var range = leap.Range;
        DrawBorderFromCircleRadius(args, xform.Coordinates.Position, range.Float(), color);
    }

    private void DrawCharge(
        in OverlayDrawArgs args,
        EntityUid player,
        TransformComponent xform,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoChargeComponent charge)
    {
        var color = ChargeOutlineColor.WithAlpha(OutlineAlpha);
        DrawBorderFromCircleRadius(args, xform.Coordinates.Position, charge.Range, color);
    }

    private void DrawForTheHiveRange(
    in OverlayDrawArgs args,
    EntityUid player,
    TransformComponent xform,
    MapCoordinates originMap,
    MapCoordinates mousePos,
    XenoEnergyComponent energy,
    ForTheHiveComponent forTheHive)
    {
        // Burn then acid range
        var color = ForTheHiveBurnOutlineColor.WithAlpha(OutlineAlpha);
        var range = _forTheHive.GetForTheHiveRange(energy, forTheHive.BurnRangeRatio);
        DrawBorderFromCircleRadius(args, xform.Coordinates.Position, range, color);

        color = ForTheHiveAcidOutlineColor.WithAlpha(OutlineAlpha);
        range = _forTheHive.GetForTheHiveRange(energy, forTheHive.AcidRangeRatio);
        DrawBorderFromCircleRadius(args, xform.Coordinates.Position, range, color);
    }

    private void DrawLinePreview(
        in OverlayDrawArgs args,
        EntityUid player,
        EntityCoordinates fromCoordinates,
        MapCoordinates target,
        float range,
        Color color,
        bool ignoreCades = false)
    {
        var toCoordinates = _transform.ToCoordinates(player, target);
        var tiles = _line.DrawLine(fromCoordinates, toCoordinates, TimeSpan.Zero, range, out var blocker, hitBlocker: true, ignoreBarricades: ignoreCades);
        if (tiles.Count == 0)
            return;

        DrawTileBorderFromLineTiles(args, tiles, color);

        if (blocker != null && TryGetEntityTile(blocker.Value, out var blockerInfo))
        {
            DrawTileMarker(args.WorldHandle, blockerInfo, BlockerOutlineColor.WithAlpha(OutlineAlpha));
        }
    }

    private void DrawTileBorderFromLineTiles(in OverlayDrawArgs args, List<LineTile> tiles, Color color)
    {
        var tilesByGrid = new Dictionary<EntityUid, TileSet>();
        foreach (var tile in tiles)
        {
            if (tile.Coordinates.MapId != args.MapId)
                continue;

            if (!_mapSystem.TryFindGridAt(tile.Coordinates, out var gridUid, out var grid))
                continue;

            var indices = _mapSystem.CoordinatesToTile(gridUid, grid, tile.Coordinates);
            if (!tilesByGrid.TryGetValue(gridUid, out var set))
            {
                set = new TileSet(grid);
                tilesByGrid.Add(gridUid, set);
            }

            set.Tiles.Add(indices);
        }

        foreach (var (gridUid, set) in tilesByGrid)
        {
            DrawTileBorder(args.WorldHandle, gridUid, set.Grid, set.Tiles, color);
        }
    }

    private void DrawBorderFromCircleRadius(in OverlayDrawArgs args, Vector2 center, float radius, Color color, int points = 32)
    {
        var vertices = new HashSet<Vector2>();
        Angle drawAngle = 0;
        Vector2 rotateVector = Vector2.UnitY * radius;

        for (int i = 0; i < points; i++)
        {
            vertices.Add(center + drawAngle.RotateVec(rotateVector));
            drawAngle += (Math.PI * 2) / points;
        }

        DrawPolygonBorder(args.WorldHandle, vertices, color);

    }

    private void DrawBorderFromBox2Rotated(in OverlayDrawArgs args, Box2Rotated box, Color color)
    {
        var vertices = new HashSet<Vector2>
        {
            box.BottomLeft,
            box.BottomRight,
            box.TopRight,
            box.TopLeft
        };

        DrawPolygonBorder(args.WorldHandle, vertices, color);
    }

    private void DrawLandingCircle(in OverlayDrawArgs args, MapCoordinates target, float radius, Color color)
    {
        DrawBorderFromCircleRadius(args, target.Position, radius, color);
    }

    private void DrawLandingSquare(in OverlayDrawArgs args, MapCoordinates target, Color color)
    {
        if (!_mapSystem.TryFindGridAt(target, out var gridUid, out var grid))
            return;

        var box = Box2.CenteredAround(target.Position, Vector2.One);
        DrawBorderFromBox2Rotated(args, new Box2Rotated(box), color);
    }

    private bool TryGetResinSurgeDirectTarget(MapCoordinates mousePos, out TileInfo target)
    {
        target = default;
        if (_stateManager.CurrentState is not GameplayStateBase screen)
            return false;

        var entity = screen.GetClickedEntity(mousePos);
        if (entity == null ||
            (!_reinforcableQ.HasComp(entity.Value) &&
             !_fruitQ.HasComp(entity.Value) &&
             !_weedsQ.HasComp(entity.Value)))
        {
            return false;
        }

        return TryGetEntityTile(entity.Value, out target);
    }

    private void DrawTileSquare(DrawingHandleWorld handle, TileInfo center, int radius, Color color)
    {
        var tiles = new HashSet<Vector2i>();
        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                tiles.Add(center.Indices + new Vector2i(x, y));
            }
        }

        DrawTileBorder(handle, center.GridUid, center.Grid, tiles, color);
    }

    private void DrawResinSurgeSquare(DrawingHandleWorld handle, MapCoordinates originMap, TileInfo center, int radius)
    {
        var validTiles = new HashSet<Vector2i>();
        var invalidTiles = new HashSet<Vector2i>();
        var rangeSquared = MathF.Pow(_resinSurgeQ.GetComponent(_player.LocalEntity!.Value).Range, 2);

        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                var tile = center.Indices + new Vector2i(x, y);
                var tileCenter = _mapSystem.GridTileToWorld(center.GridUid, center.Grid, tile);
                if ((tileCenter.Position - originMap.Position).LengthSquared() <= rangeSquared)
                    validTiles.Add(tile);
                else
                    invalidTiles.Add(tile);
            }
        }

        DrawTileBorder(handle, center.GridUid, center.Grid, validTiles, ResinSurgeOutlineColor.WithAlpha(OutlineAlpha));
        DrawTileBorder(handle, center.GridUid, center.Grid, invalidTiles, InvalidOutlineColor.WithAlpha(OutlineAlpha));
    }

    private void DrawAcidMineSquare(DrawingHandleWorld handle, MapCoordinates originMap, TileInfo center, int radius, float range)
    {
        var validTiles = new HashSet<Vector2i>();
        var invalidTiles = new HashSet<Vector2i>();
        var rangeSquared = range * range;

        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                var tile = center.Indices + new Vector2i(x, y);
                var tileCenter = _mapSystem.GridTileToWorld(center.GridUid, center.Grid, tile);
                if ((tileCenter.Position - originMap.Position).LengthSquared() <= rangeSquared)
                    validTiles.Add(tile);
                else
                    invalidTiles.Add(tile);
            }
        }

        DrawTileBorder(handle, center.GridUid, center.Grid, validTiles, AcidMineOutlineColor.WithAlpha(OutlineAlpha));
        DrawTileBorder(handle, center.GridUid, center.Grid, invalidTiles, InvalidOutlineColor.WithAlpha(OutlineAlpha));
    }

    private bool TryGetTileIndices(MapCoordinates coordinates, out TileInfo info)
    {
        info = default;
        if (!_mapSystem.TryFindGridAt(coordinates, out var gridUid, out var grid))
            return false;

        var indices = _mapSystem.CoordinatesToTile(gridUid, grid, coordinates);
        info = new TileInfo(gridUid, grid, indices);
        return true;
    }

    private bool TryGetEntityTile(EntityUid entity, out TileInfo info)
    {
        var coordinates = _transform.GetMapCoordinates(entity);
        return TryGetTileIndices(coordinates, out info);
    }

    private void DrawTileMarker(DrawingHandleWorld handle, TileInfo info, Color color)
    {
        var tiles = new HashSet<Vector2i> { info.Indices };
        DrawTileBorder(handle, info.GridUid, info.Grid, tiles, color);
    }

    private void DrawTileBorder(DrawingHandleWorld handle, EntityUid gridUid, MapGridComponent grid, HashSet<Vector2i> tiles, Color color)
    {
        if (tiles.Count == 0)
            return;

        var tileSize = grid.TileSize;
        var gridMatrix = _transform.GetWorldMatrix(gridUid);

        foreach (var indices in tiles)
        {
            var baseLocal = _mapSystem.TileToVector((gridUid, grid), indices);
            var bottomLeft = Vector2.Transform(baseLocal, gridMatrix);
            var bottomRight = Vector2.Transform(baseLocal + new Vector2(tileSize, 0f), gridMatrix);
            var topLeft = Vector2.Transform(baseLocal + new Vector2(0f, tileSize), gridMatrix);
            var topRight = Vector2.Transform(baseLocal + grid.TileSizeVector, gridMatrix);

            if (!tiles.Contains(new Vector2i(indices.X, indices.Y + 1)))
                DrawEdge(handle, topLeft, topRight, color);
            if (!tiles.Contains(new Vector2i(indices.X, indices.Y - 1)))
                DrawEdge(handle, bottomLeft, bottomRight, color);
            if (!tiles.Contains(new Vector2i(indices.X + 1, indices.Y)))
                DrawEdge(handle, bottomRight, topRight, color);
            if (!tiles.Contains(new Vector2i(indices.X - 1, indices.Y)))
                DrawEdge(handle, bottomLeft, topLeft, color);
        }
    }

    private void DrawTileFilled(DrawingHandleWorld handle, EntityUid gridUid, MapGridComponent grid, HashSet<Vector2i> tiles, Color color)
    {
        if (tiles.Count == 0)
            return;

        var halfTileSize = grid.TileSizeHalfVector;

        // Overcommented to maybe help make the grid -> world stuff less confusing, because it certainly confused me.
        // This is essentially the same as converting from grid-based `EntityCoordinates` to world-based `MapCoordinates`,
        // just using raw `Vector2`s instead of the structs since they would fetch the grid's pos+rot for each tile rather than just once.
        // (maybe a small optimisation, but this is potentially a lot of tiles updating every frame)

        // This grid's position and rotation relative to the base world.
        var (worldPos, worldRot) = _transform.GetWorldPositionRotation(gridUid);
        // Transform matrix to quickly convert from grid-based coords to world coords.
        var gridMatrix = Matrix3Helpers.CreateTransform(worldPos, worldRot);

        foreach (var indices in tiles)
        {
            // Grid-based coords of the center point of this tile.
            var localCenter = _mapSystem.TileCenterToVector(gridUid, grid, indices);
            // "Real" world coords of the center point.
            var worldCenter = Vector2.Transform(localCenter, gridMatrix);

            // A tile-sized `Box2` centered around `worldCenter`.
            var centeredBox = new Box2(worldCenter - halfTileSize, worldCenter + halfTileSize);
            // `centeredBox` rotated to match the rotation of the grid, and thus the rotation of the tile.
            var rotatedBox = new Box2Rotated(centeredBox, worldRot, worldCenter);

            handle.DrawRect(rotatedBox, color);
        }
    }

    private void DrawPolygonBorder(DrawingHandleWorld handle, HashSet<Vector2> vertices, Color color)
    {
        if (vertices.Count == 0)
            return;

        var isFirst = true;
        Vector2? first = vertices.FirstOrNull();
        Vector2? previous = first;

        foreach (var vertex in vertices)
        {
            if (isFirst)
            {
                isFirst = false;
                continue;
            }

            if (previous != null)
                DrawEdge(handle, previous.Value, vertex, color);

            previous = vertex;
        }

        if (previous != null && first != null)
            DrawEdge(handle, previous.Value, first.Value, color);
    }

    private int GetBombardRadius(EntProtoId projectile)
    {
        if (!_prototypes.TryIndex<EntityPrototype>(projectile, out var projectileProto))
            return BombardDefaultRadius;

        if (!projectileProto.TryComp<SpawnOnTerminateComponent>(out var spawn, _componentFactory))
            return BombardDefaultRadius;

        if (!_prototypes.TryIndex<EntityPrototype>(spawn.Spawn, out var smokeProto))
            return BombardDefaultRadius;

        if (smokeProto.TryComp<EvenSmokeComponent>(out var evenSmoke, _componentFactory))
            return evenSmoke.Range;

        return BombardDefaultRadius;
    }

    private Color GetBombardColor(EntProtoId projectile)
    {
        if (_prototypes.TryIndex<EntityPrototype>(projectile, out var projectileProto) &&
            projectileProto.TryComp<SpawnOnTerminateComponent>(out var spawn, _componentFactory) &&
            _prototypes.TryIndex<EntityPrototype>(spawn.Spawn, out var smokeProto) &&
            smokeProto.TryComp<SpriteComponent>(out var sprite, _componentFactory))
        {
            return sprite.Color;
        }

        return BombardFallbackColor;
    }

    private int GetProjectileCollisionMask(EntProtoId projectile)
    {
        if (_prototypes.TryIndex<EntityPrototype>(projectile, out var projectileProto) &&
            projectileProto.TryComp<FixturesComponent>(out var fixtures, _componentFactory))
        {
            var mask = 0;
            foreach (var fixture in fixtures.Fixtures.Values)
            {
                mask |= fixture.CollisionMask;
            }

            if (mask != 0)
                return mask;
        }

        return (int)(CollisionGroup.Impassable | CollisionGroup.BulletImpassable | CollisionGroup.XenoProjectileImpassable);
    }

    private MapCoordinates AdjustProjectileImpact(EntProtoId projectile, MapCoordinates origin, MapCoordinates impact)
    {
        if (_prototypes.TryIndex<EntityPrototype>(projectile, out var projectileProto) &&
            projectileProto.TryComp<SpawnOnTerminateComponent>(out var spawn, _componentFactory) &&
            spawn.SpawnOffset > 0)
        {
            var delta = impact.Position - origin.Position;
            if (delta.LengthSquared() > 0f)
                return impact.Offset(delta.Normalized() * spawn.SpawnOffset);
        }

        return impact;
    }

    private bool TryGetProjectileImpact(
        MapCoordinates origin,
        MapCoordinates target,
        int collisionMask,
        EntityUid? ignored,
        out EntityUid? hitEntity,
        out MapCoordinates hitCoordinates)
    {
        hitEntity = null;
        hitCoordinates = target;

        var direction = target.Position - origin.Position;
        var distance = direction.Length();
        if (distance <= 0f)
            return false;

        var ray = new CollisionRay(origin.Position, direction / distance, collisionMask);
        foreach (var result in _physics.IntersectRay(origin.MapId, ray, distance, ignored, returnOnFirstHit: true))
        {
            hitEntity = result.HitEntity;
            hitCoordinates = new MapCoordinates(result.HitPos, origin.MapId);
            return true;
        }

        return false;
    }

    private static void DrawEdge(DrawingHandleWorld handle, Vector2 from, Vector2 to, Color color)
    {
        DrawSegment(handle, from, to, color, OutlineThickness);
    }

    private static void DrawSegment(DrawingHandleWorld handle, Vector2 from, Vector2 to, Color color, float thickness)
    {
        var delta = to - from;
        if (delta.LengthSquared() <= 0f || thickness <= 0f)
        {
            handle.DrawLine(from, to, color);
            return;
        }

        var half = thickness * 0.5f;
        if (Math.Abs(delta.X) < 0.001f)
        {
            var x = from.X;
            var minY = Math.Min(from.Y, to.Y);
            var maxY = Math.Max(from.Y, to.Y);
            var box = new Box2(new Vector2(x - half, minY), new Vector2(x + half, maxY));
            handle.DrawRect(box, color);
            return;
        }

        if (Math.Abs(delta.Y) < 0.001f)
        {
            var y = from.Y;
            var minX = Math.Min(from.X, to.X);
            var maxX = Math.Max(from.X, to.X);
            var box = new Box2(new Vector2(minX, y - half), new Vector2(maxX, y + half));
            handle.DrawRect(box, color);
            return;
        }

        var length = delta.Length();
        var mid = (from + to) * 0.5f;
        var angle = delta.ToAngle();
        var rect = new Box2(-length / 2f, -half, length / 2f, half);
        var rotated = new Box2Rotated(rect.Translated(mid), angle, mid);
        handle.DrawRect(rotated, color);
    }

    private readonly record struct TileInfo(EntityUid GridUid, MapGridComponent Grid, Vector2i Indices);

    private sealed class TileSet
    {
        public readonly MapGridComponent Grid;
        public readonly HashSet<Vector2i> Tiles = new();

        public TileSet(MapGridComponent grid)
        {
            Grid = grid;
        }
    }
}
