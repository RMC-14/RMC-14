using Content.Client._RMC14.Xenonids.Effects;
using Content.Client._RMC14.Xenonids.Stab;
using Content.Client.Gameplay;
using Content.Client.UserInterface.Systems.Actions;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Line;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Projectiles;
using Content.Shared._RMC14.Smoke;
using Content.Shared._RMC14.Tether;
using Content.Shared._RMC14.Xenonids.Abduct;
using Content.Shared._RMC14.Xenonids.AcidMine;
using Content.Shared._RMC14.Xenonids.Bombard;
using Content.Shared._RMC14.Xenonids.Burrow;
using Content.Shared._RMC14.Xenonids.Cleave;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Construction.Events;
using Content.Shared._RMC14.Xenonids.Construction.Tunnel;
using Content.Shared._RMC14.Xenonids.DeployTraps;
using Content.Shared._RMC14.Xenonids.Destroy;
using Content.Shared._RMC14.Xenonids.Dislocate;
using Content.Shared._RMC14.Xenonids.Effects;
using Content.Shared._RMC14.Xenonids.Empower;
using Content.Shared._RMC14.Xenonids.Energy;
using Content.Shared._RMC14.Xenonids.Fling;
using Content.Shared._RMC14.Xenonids.Fruit.Components;
using Content.Shared._RMC14.Xenonids.Headbutt;
using Content.Shared._RMC14.Xenonids.Heal;
using Content.Shared._RMC14.Xenonids.Lunge;
using Content.Shared._RMC14.Xenonids.Pierce;
using Content.Shared._RMC14.Xenonids.Projectile.Bone;
using Content.Shared._RMC14.Xenonids.Projectile.Parasite;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Ball;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Dissolver;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Scattered;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Shotgun;
using Content.Shared._RMC14.Xenonids.Punch;
using Content.Shared._RMC14.Xenonids.ResinSurge;
using Content.Shared._RMC14.Xenonids.Retrieve;
using Content.Shared._RMC14.Xenonids.Spray;
using Content.Shared._RMC14.Xenonids.Stab;
using Content.Shared._RMC14.Xenonids.TailJab;
using Content.Shared._RMC14.Xenonids.TailSeize;
using Content.Shared._RMC14.Xenonids.Tumble;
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
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Content.Shared._RMC14.Xenonids.ScissorCut;
using Robust.Shared.Utility;
using Content.Shared._RMC14.Xenonids.HighGallop;
using Content.Shared._RMC14.Xenonids.Tail_Lash;
using Content.Shared._RMC14.Xenonids.Flurry;
using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared._RMC14.Xenonids.Charge;

namespace Content.Client._RMC14.Xenonids.Targeting;

public sealed class XenoAbilityPreviewOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV | OverlaySpace.WorldSpace;

    private static readonly Color BlockerOutlineColor = new Color(0.65f, 0.65f, 0.65f);
    private static readonly Color TunnelAllowedFillColor = Color.Green.WithAlpha(0.25f);
    private static readonly Color TunnelAllowedOutlineColor = Color.Green.WithAlpha(0.5f);
    private static readonly Color RangeCircleColor = Color.FromHex("#D7001D");
    private static readonly Color UnreadyHookColor = new Color(4f, 4f, 4f);

    private static readonly Color AcidColor = Color.FromHex("#7DFF4A");
    private static readonly Color SpikeColor = Color.FromHex("#D79600");

    private static readonly EntProtoId InvalidPerimeter = "RMCEffectXenoTelegraphPerimeterRed";
    private static readonly EntProtoId DestroyPerimeter = "RMCEffectXenoTelegraphPerimeterBrown";
    private static readonly EntProtoId WeedsPerimeter = "RMCEffectXenoTelegraphPerimeterGreen";

    private static readonly (Vector2i Offset, XenoTelegraphPerimeterEdges Edge)[] Cardinals =
    {
        (Vector2i.Up, XenoTelegraphPerimeterEdges.North),
        (Vector2i.Down, XenoTelegraphPerimeterEdges.South),
        (Vector2i.Right, XenoTelegraphPerimeterEdges.East),
        (Vector2i.Left, XenoTelegraphPerimeterEdges.West),
    };

    private static readonly string[] PerimeterStates =
        Enumerable.Range(0, 16).Select(i => i.ToString()).ToArray();

    private static readonly SpriteSpecifier.Rsi AimMarker =
        new(new ResPath("_RMC14/Effects/xeno_telegraph.rsi"), "xeno_telegraph_stomp_anim");

    private static readonly SpriteSpecifier.Rsi TintedAimMarker =
        new(new ResPath("_RMC14/Effects/xeno_telegraph.rsi"), "xeno_telegraph_aim");

    private static readonly ProtoId<TagPrototype> AirlockTag = "Airlock";
    private static readonly ProtoId<TagPrototype> SpreaderIgnoreTag = "SpreaderIgnore";
    private static readonly ProtoId<TagPrototype> StructureTag = "Structure";

    private const float PreviewAlpha = 0.6f;
    private const float OutlineAlpha = 0.8f;
    private const float OutlineThickness = 0.1f;
    private const int BombardDefaultRadius = 3;
    private const float AcidMineFrameTime = 0.25f;

    private readonly IEntityManager _ents;
    private readonly IInputManager _input;
    private readonly IEyeManager _eye;
    private readonly IPlayerManager _player;
    private readonly IUserInterfaceManager _ui;
    private readonly IConfigurationManager _config;
    private readonly IPrototypeManager _prototypes;
    private readonly IComponentFactory _componentFactory;
    private readonly IStateManager _stateManager;
    private readonly XenoAcidMineSystem _acidMine;
    private readonly AreaSystem _area;
    private readonly XenoDeployTrapsSystem _deployTraps;
    private readonly LineSystem _line;
    private readonly SharedMapSystem _mapSystem;
    private readonly SharedXenoResinSurgeSystem _resinSurge;
    private readonly SharedTransformSystem _transform;
    private readonly SpriteSystem _sprite;
    private readonly TagSystem _tags;
    private readonly TurfSystem _turf;
    private readonly XenoAbilityPreviewSystem _preview;
    private readonly XenoEffectSystem _xenoEffect;
    private readonly XenoTailStabSystem _tailStab;
    private readonly EntityQuery<ActionsComponent> _actionsQ;
    private readonly EntityQuery<AlmayerComponent> _almayerQ;
    private readonly EntityQuery<BlockXenoConstructionComponent> _blockXenoConstructionQ;
    private readonly EntityQuery<EntityTargetActionComponent> _entityTargetQ;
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
    private readonly EntityQuery<XenoTailJabComponent> _tailJabQ;
    private readonly EntityQuery<XenoTailStabComponent> _tailStabQ;
    private readonly EntityQuery<XenoFlurryComponent> _flurryQ;
    private readonly EntityQuery<XenoLeapComponent> _leapQ;
    private readonly EntityQuery<XenoChargeComponent> _chargeQ;
    private readonly EntityQuery<XenoSuperEmpoweredComponent> _superEmpoweredQ;
    private readonly EntityQuery<XenoActionEnergyComponent> _actionEnergyQ;
    private readonly EntityQuery<XenoHealComponent> _healQ;
    private readonly EntityQuery<XenoLungeComponent> _lungeQ;
    private readonly EntityQuery<FixturesComponent> _fixturesQ;
    private readonly EntityQuery<PhysicsComponent> _physicsQ;
    private readonly EntityQuery<SpriteComponent> _spriteQ;
    private readonly EntityQuery<TransformComponent> _xformQ;

    private Box2Rotated? _lastWorldBounds;
    private readonly HashSet<Vector2i> _tunnleableTileCache = [];
    private readonly Dictionary<(EntProtoId Id, XenoTelegraphPerimeterEdges Edges, bool Ready), EntityUid> _effectSprites = new();
    private readonly List<MapCoordinates> _cells = new();
    private readonly HashSet<Vector2i> _tiles = new();
    private readonly HashSet<Vector2i> _markerTiles = new();
    private readonly Queue<(Vector2i Indices, int Distance)> _smokeFrontier = new();

    public XenoAbilityPreviewOverlay(IEntityManager ents, XenoAbilityPreviewSystem preview)
    {
        _ents = ents;
        _preview = preview;
        _input = IoCManager.Resolve<IInputManager>();
        _eye = IoCManager.Resolve<IEyeManager>();
        _player = IoCManager.Resolve<IPlayerManager>();
        _ui = IoCManager.Resolve<IUserInterfaceManager>();
        _config = IoCManager.Resolve<IConfigurationManager>();
        _prototypes = IoCManager.Resolve<IPrototypeManager>();
        _componentFactory = IoCManager.Resolve<IComponentFactory>();
        _stateManager = IoCManager.Resolve<IStateManager>();
        _acidMine = ents.System<XenoAcidMineSystem>();
        _area = ents.System<AreaSystem>();
        _deployTraps = ents.System<XenoDeployTrapsSystem>();
        _line = ents.System<LineSystem>();
        _mapSystem = ents.System<SharedMapSystem>();
        _resinSurge = ents.System<SharedXenoResinSurgeSystem>();
        _sprite = ents.System<SpriteSystem>();
        _tags = ents.System<TagSystem>();
        _transform = ents.System<SharedTransformSystem>();
        _turf = ents.System<TurfSystem>();
        _xenoEffect = ents.System<XenoEffectSystem>();
        _tailStab = ents.System<XenoTailStabSystem>();
        _actionsQ = ents.GetEntityQuery<ActionsComponent>();
        _almayerQ = ents.GetEntityQuery<AlmayerComponent>();
        _blockXenoConstructionQ = ents.GetEntityQuery<BlockXenoConstructionComponent>();
        _entityTargetQ = ents.GetEntityQuery<EntityTargetActionComponent>();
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
        _tailJabQ = ents.GetEntityQuery<XenoTailJabComponent>();
        _tailStabQ = ents.GetEntityQuery<XenoTailStabComponent>();
        _flurryQ = ents.GetEntityQuery<XenoFlurryComponent>();
        _leapQ = ents.GetEntityQuery<XenoLeapComponent>();
        _chargeQ = ents.GetEntityQuery<XenoChargeComponent>();
        _superEmpoweredQ = ents.GetEntityQuery<XenoSuperEmpoweredComponent>();
        _actionEnergyQ = ents.GetEntityQuery<XenoActionEnergyComponent>();
        _healQ = ents.GetEntityQuery<XenoHealComponent>();
        _lungeQ = ents.GetEntityQuery<XenoLungeComponent>();
        _fixturesQ = ents.GetEntityQuery<FixturesComponent>();
        _physicsQ = ents.GetEntityQuery<PhysicsComponent>();
        _spriteQ = ents.GetEntityQuery<SpriteComponent>();
        _xformQ = ents.GetEntityQuery<TransformComponent>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (!_config.GetCVar(RMCCVars.RMCXenoAbilityPreviews))
            return;

        var modulate = args.WorldHandle.Modulate;
        args.WorldHandle.Modulate = modulate.WithAlpha(modulate.A * PreviewAlpha);
        DrawPreview(args);
        args.WorldHandle.Modulate = modulate;
    }

    private void DrawPreview(in OverlayDrawArgs args)
    {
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
            DrawBurrowRange(args, originMap, burrowRange.Value);
        }

        if (actionController.SelectingTargetFor is not { } action)
        {
            if (args.Space == OverlaySpace.WorldSpaceBelowFOV && originMap.MapId == args.MapId)
                DrawUntargeted(args, originMap);

            return;
        }

        var mousePos = _eye.PixelToMap(_input.MouseScreenPosition);
        if (mousePos.MapId == MapId.Nullspace)
            return;

        if (originMap.MapId != mousePos.MapId)
            return;

        if (_entityTargetQ.TryComp(action, out var throwTarget) &&
            throwTarget.Event
                is XenoFlingActionEvent
                or XenoPunchActionEvent
                or XenoCleaveActionEvent
                or XenoHeadbuttActionEvent
                or XenoDislocateActionEvent)
        {
            if (args.Space == OverlaySpace.WorldSpaceBelowFOV)
            {
                DrawCircles(args, RangeCircleColor);
                DrawThrows(args);
            }

            return;
        }

        if (throwTarget?.Event is XenoRetrieveActionEvent)
        {
            if (args.Space == OverlaySpace.WorldSpaceBelowFOV)
                DrawRetrieve(args);

            return;
        }

        if (_entityTargetQ.TryComp(action, out var entityTarget) &&
            entityTarget.Event is XenoTailJabActionEvent)
        {
            if (args.Space == OverlaySpace.WorldSpaceBelowFOV &&
                _tailJabQ.TryComp(player.Value, out var tailJab) &&
                _targetActionQ.TryComp(action, out var targetAction))
            {
                DrawTailJab(args, originMap, mousePos, tailJab, targetAction.Range);
            }

            return;
        }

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

                DrawBombard(args, originMap, bombard);
                break;
            case XenoResinSurgeActionEvent:
                if (!_resinSurgeQ.TryComp(player.Value, out var resinSurge))
                    return;

                DrawResinSurge(args, player.Value, mousePos, resinSurge);
                break;
            case XenoAcidMineActionEvent:
                if (!_acidMineQ.TryComp(player.Value, out var acidMine))
                    return;

                if (!TryGetTileIndices(mousePos, out var acidMineTile))
                    return;

                DrawAcidMineSquare(args, player.Value, mousePos, acidMineTile, acidMine);
                break;
            case XenoDeployTrapsActionEvent:
                if (!_deployTrapsQ.TryComp(player.Value, out var deployTraps))
                    return;
                DrawDeployTraps(args, player.Value, originMap, mousePos, deployTraps);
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

            case XenoTailStabEvent tailStab:
                if (!_tailStabQ.TryComp(player.Value, out var stab))
                    return;
                DrawTailStab(args, (player.Value, stab), originMap, mousePos, tailStab);
                break;

            case XenoTailSeizeActionEvent:
                DrawTailSeize(args, originMap);
                break;

            case XenoAcidBallActionEvent:
            case XenoAcidShotgunActionEvent:
            case XenoDissolverBombardActionEvent:
                DrawProjectile(args, originMap, AcidColor);
                break;

            case XenoBoneChipsActionEvent:
                DrawProjectile(args, originMap, SpikeColor);
                break;

            case XenoScatteredSpitActionEvent:
                DrawProjectile(args, originMap, _actionEnergyQ.HasComp(action) ? SpikeColor : AcidColor);
                break;

            case XenoDestroyActionEvent:
                DrawLocation(args, mousePos, 1, DestroyPerimeter);
                break;

            case XenoExpandWeedsActionEvent:
                DrawLocation(args, mousePos, 0, WeedsPerimeter);
                break;

            case XenoHealActionEvent:
                if (!_healQ.TryComp(player.Value, out var heal))
                    return;
                DrawBorderFromCircleRadius(args, mousePos.Position, heal.Radius, AcidColor.WithAlpha(OutlineAlpha));
                break;

            case XenoLungeActionEvent:
                if (!_lungeQ.TryComp(player.Value, out var lunge))
                    return;
                DrawBorderFromCircleRadius(args, originMap.Position, lunge.Range, RangeCircleColor.WithAlpha(OutlineAlpha));
                break;

            case XenoTumbleActionEvent:
            case XenoThrowParasiteActionEvent:
                DrawThrows(args);
                break;

            case XenoScissorCutActionEvent:
                if (!_scissorsQ.TryComp(player.Value, out var scissors))
                    return;
                DrawScissors(args, player.Value, originMap, mousePos, scissors);
                break;

            case XenoHighGallopActionEvent:
                if (!_highGallopQ.TryComp(player.Value, out var highGallop))
                    return;
                DrawHighGallop(args, player.Value, originMap, mousePos, highGallop);
                break;

            case XenoTailLashActionEvent:
                if (!_tailLashQ.TryComp(player.Value, out var tailLash))
                    return;
                DrawTailLash(args, player.Value, originMap, mousePos, tailLash);
                break;

            case XenoFlurryActionEvent:
                if (!_flurryQ.TryComp(player.Value, out var flurry))
                    return;
                DrawFlurry(args, player.Value, originMap, mousePos, flurry);
                break;

            case XenoChargeActionEvent:
                if (!_chargeQ.TryComp(player.Value, out var charge))
                    return;
                DrawCharge(args, originMap, mousePos, charge);
                break;

            case XenoLeapActionEvent:
                if (!_leapQ.TryComp(player.Value, out var leap))
                    return;
                DrawLeap(args, originMap, mousePos, leap);
                break;

            case XenoDigTunnelActionEvent tunnelEvent:
                DrawTunnelableTiles(args, originMap, tunnelEvent);
                break;
        }
    }

    private void DrawResinSurge(
        in OverlayDrawArgs args,
        EntityUid player,
        MapCoordinates mousePos,
        XenoResinSurgeComponent resinSurge)
    {
        if (!TryGetTileIndices(mousePos, out var targetTile))
            return;

        var target = _transform.ToCoordinates(targetTile.GridUid, mousePos);
        var perimeter = _resinSurge.CanReach((player, resinSurge), target) ? resinSurge.PreviewPerimeter : InvalidPerimeter;
        if (TryGetResinSurgeDirectTarget(mousePos, out var directTargetTile))
        {
            _tiles.Clear();
            _tiles.Add(directTargetTile.Indices);
            DrawPerimeterEffects(args, directTargetTile.GridUid, directTargetTile.Grid, _tiles, perimeter);
            return;
        }

        var radius = resinSurge.StickyResinRadius;
        DrawPerimeterEffects(args, targetTile.GridUid, targetTile.Grid, GetSquareTiles(targetTile.Indices, radius), perimeter);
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

        DrawLineEffects(args, player, xform.Coordinates, mousePos, spray.Range, spray.PreviewTelegraph);
    }

    private void DrawDeployTraps(
        in OverlayDrawArgs args,
        EntityUid player,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoDeployTrapsComponent deployTraps)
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
        _tiles.Clear();
        for (var i = -radius; i <= radius; i++)
        {
            _tiles.Add(centerTile + orthoTile * i);
        }

        var traps = new Entity<XenoDeployTrapsComponent>(player, deployTraps);
        var valid = _deployTraps.IsInRange(traps, mousePos) && _deployTraps.HasLineOfSight(traps, mousePos);
        DrawPerimeterEffects(args, gridUid, grid, _tiles, valid ? deployTraps.PreviewPerimeter : InvalidPerimeter);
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

        DrawLineEffects(args, player, xform.Coordinates, mousePos, abduct.Range, abduct.Telegraph);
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

        var toCoordinates = _transform.ToCoordinates(player, mousePos);
        var tiles = _line.DrawLine(xform.Coordinates, toCoordinates, TimeSpan.Zero, (int)pierce.Range, out var blocker, ignoreBarricades: true);
        if (tiles.Count == 0)
            return;

        var target = _xenoEffect.GetLineEnd(originMap, mousePos, tiles, blocker);
        DrawTail(args, originMap, target, pierce.TelegraphEffect);

        if (blocker != null && TryGetEntityTile(blocker.Value, out var blockerInfo))
            DrawTileMarker(args.WorldHandle, blockerInfo, BlockerOutlineColor.WithAlpha(OutlineAlpha));
    }

    private void DrawTailStab(
        in OverlayDrawArgs args,
        Entity<XenoTailStabComponent> stab,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoTailStabEvent ev)
    {
        if (!_tailStab.GetStats(stab, ev.UseAltTailStab).ShowTail)
            return;

        var end = _tailStab.GetMissEnd(stab, originMap, mousePos);
        DrawTail(args, originMap, end, _preview.TailEffect ?? _tailStab.GetTail(stab));
    }

    private void DrawTailJab(
        in OverlayDrawArgs args,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoTailJabComponent tailJab,
        float range)
    {
        var end = new MapCoordinates(ClampToRange(originMap, mousePos, range), originMap.MapId);
        DrawTail(args, originMap, end, tailJab.TelegraphEffect);
    }

    private void DrawTailSeize(in OverlayDrawArgs args, MapCoordinates originMap)
    {
        if (_preview.Flight is not { } flight)
            return;

        DrawHook(args, originMap.Position, flight.Direction, flight.Length, flight.Projectile);
        DrawBlocker(args, flight.Blocker);
    }

    private void DrawProjectile(in OverlayDrawArgs args, MapCoordinates originMap, Color color)
    {
        var outline = GetColor(color.WithAlpha(OutlineAlpha));
        XenoOverlayDrawing.DrawDashedPath(args.WorldHandle, _preview.Spread, outline);

        if (_preview.Flight is not { } flight)
            return;

        var end = originMap.Position + flight.Direction * flight.Distance;
        XenoOverlayDrawing.DrawDashedLine(args.WorldHandle, originMap.Position, end, outline);
        DrawAimMarker(args, end, TintedAimMarker, color);
        DrawBlocker(args, flight.Blocker);
    }

    private void DrawThrows(in OverlayDrawArgs args)
    {
        var color = GetColor(RangeCircleColor.WithAlpha(OutlineAlpha));
        foreach (var path in _preview.Throws)
        {
            XenoOverlayDrawing.DrawDashedLine(args.WorldHandle, path.Start, path.End, color);
            DrawAimMarker(args, path.End);
            DrawBlocker(args, path.Blocker);
        }
    }

    private void DrawRetrieve(in OverlayDrawArgs args)
    {
        foreach (var path in _preview.Throws)
        {
            XenoOverlayDrawing.DrawDashedLine(args.WorldHandle, path.Start, path.End, GetColor(AcidColor.WithAlpha(OutlineAlpha)));
        }
    }

    private void DrawUntargeted(in OverlayDrawArgs args, MapCoordinates originMap)
    {
        DrawCircles(args, RangeCircleColor);

        if (_preview.DeadZone.Count > 0)
            DrawBarrage(args);
        else
            XenoOverlayDrawing.DrawDashedPath(args.WorldHandle, _preview.Spread, GetColor(SpikeColor.WithAlpha(OutlineAlpha)));

        if (_preview.Area.Count == 0 || !TryGetTileIndices(originMap, out var tile))
            return;

        _tiles.Clear();
        foreach (var offset in _preview.Area)
        {
            _tiles.Add(tile.Indices + offset);
        }

        DrawPerimeterEffects(args, tile.GridUid, tile.Grid, _tiles, WeedsPerimeter);
    }

    private void DrawCircles(in OverlayDrawArgs args, Color color)
    {
        foreach (var (center, radius) in _preview.Circles)
        {
            DrawBorderFromCircleRadius(args, center, radius, color.WithAlpha(OutlineAlpha));
        }
    }

    private void DrawBarrage(in OverlayDrawArgs args)
    {
        var spread = _preview.Spread;
        var deadZone = _preview.DeadZone;
        XenoOverlayDrawing.DrawDashedPath(args.WorldHandle, deadZone, BlockerOutlineColor.WithAlpha(OutlineAlpha));

        var color = GetColor(AcidColor.WithAlpha(OutlineAlpha));
        var phase = 0f;
        for (var i = 1; i < spread.Count; i++)
        {
            // walls can cut the cone off inside the dead zone
            if (spread[i - 1] != deadZone[i - 1] || spread[i] != deadZone[i])
                phase = XenoOverlayDrawing.DrawDashedLine(args.WorldHandle, spread[i - 1], spread[i], color, phase: phase);
        }
    }

    private void DrawLocation(in OverlayDrawArgs args, MapCoordinates mousePos, int radius, EntProtoId perimeter)
    {
        if (!TryGetTileIndices(mousePos, out var tile))
            return;

        var effect = _preview.ValidLocation ? perimeter : InvalidPerimeter;
        DrawPerimeterEffects(args, tile.GridUid, tile.Grid, GetSquareTiles(tile.Indices, radius), effect);
    }

    private void DrawBlocker(in OverlayDrawArgs args, EntityUid? blocker)
    {
        if (blocker != null && TryGetEntityTile(blocker.Value, out var tile))
            DrawTileMarker(args.WorldHandle, tile, BlockerOutlineColor.WithAlpha(OutlineAlpha));
    }

    private void DrawHook(in OverlayDrawArgs args, Vector2 start, Vector2 direction, float length, EntityPrototype projectile)
    {
        var handle = args.WorldHandle;
        var rotation = direction.ToWorldAngle();
        Color? color = null;
        if (!_preview.Ready)
        {
            handle.UseShader(_prototypes.Index<ShaderPrototype>(XenoOverlayDrawing.GreyscaleShader).Instance());
            color = UnreadyHookColor;
        }

        length = Math.Max(length - 0.5f, 0f);
        var end = start + direction * length;
        var hook = _sprite.GetPrototypeIcon(projectile).TextureFor(Direction.South);
        handle.DrawTextureRect(hook, new Box2Rotated(Box2.CenteredAround(end, Vector2.One), rotation, end), color);

        if (projectile.TryComp<RMCTetherComponent>(out var tether, _componentFactory))
        {
            var middle = start + direction * length / 2f;
            var box = Box2.CenteredAround(middle, new Vector2(tether.TetherWidth * 2f, length));
            var texture = _sprite.GetState(new SpriteSpecifier.Rsi(tether.RsiPath, tether.TetherState)).GetFrame(RsiDirection.South, 0);
            handle.DrawTextureRect(texture, new Box2Rotated(box, rotation, middle), color);
        }

        handle.UseShader(null);
    }

    private void DrawTail(in OverlayDrawArgs args, MapCoordinates start, MapCoordinates end, EntProtoId effect)
    {
        var delta = end.Position - start.Position;
        if (delta.LengthSquared() <= 0f ||
            !_prototypes.TryIndex<EntityPrototype>(effect, out var effectProto) ||
            !effectProto.TryComp<XenoTelegraphTailComponent>(out var tail, _componentFactory))
        {
            return;
        }

        if (!_preview.Ready || tail.Tint != null)
            args.WorldHandle.UseShader(_prototypes.Index<ShaderPrototype>(XenoOverlayDrawing.GreyscaleShader).Instance());

        var segment = _sprite.GetState(tail.Segment).GetFrame(RsiDirection.South, 0);
        var tip = _sprite.GetState(tail.Tip).GetFrame(RsiDirection.South, 0);
        XenoOverlayDrawing.DrawTail(args.WorldHandle, start.Position, delta.ToWorldAngle(), delta.Length(), segment, tip, _preview.Ready ? tail.Tint : null);
        args.WorldHandle.UseShader(null);
    }

    private void DrawBombard(
        in OverlayDrawArgs args,
        MapCoordinates originMap,
        XenoBombardComponent bombard)
    {
        if (_preview.Flight is not { } flight)
            return;

        var radius = GetBombardRadius(bombard.Projectile);
        var impact = originMap.Offset(flight.Direction * flight.Distance);
        if (flight.Blocker != null)
            impact = AdjustProjectileImpact(bombard.Projectile, originMap, impact);

        DrawBlocker(args, flight.Blocker);

        var perimeterId = GetBombardPerimeter(bombard);
        var color = TryGetEffectSprite(perimeterId, out var perimeter) ? perimeter.Comp.Color : Color.White;
        if (!_mapSystem.TryFindGridAt(impact, out var gridUid, out var grid))
        {
            DrawBorderFromCircleRadius(args, impact.Position, radius, color.WithAlpha(OutlineAlpha));
            DrawAimMarker(args, impact.Position, TintedAimMarker, color);
            return;
        }

        var center = _mapSystem.CoordinatesToTile(gridUid, grid, impact);
        var aoeTiles = GetSmokeTiles(gridUid, grid, center, radius);
        DrawPerimeterEffects(args, gridUid, grid, aoeTiles, perimeterId);
        DrawAimMarker(args, _mapSystem.GridTileToWorldPos(gridUid, grid, center), TintedAimMarker, color);
    }

    private HashSet<Vector2i> GetSmokeTiles(EntityUid gridUid, MapGridComponent grid, Vector2i origin, int range)
    {
        var tiles = _tiles;
        tiles.Clear();
        tiles.Add(origin);
        _smokeFrontier.Clear();
        _smokeFrontier.Enqueue((origin, 0));
        while (_smokeFrontier.TryDequeue(out var current))
        {
            if (current.Distance >= range)
                continue;

            foreach (var (offset, _) in Cardinals)
            {
                var next = current.Indices + offset;
                if (tiles.Contains(next) ||
                    !_mapSystem.TryGetTileRef(gridUid, grid, next, out var tileRef) ||
                    tileRef.Tile.IsEmpty ||
                    BlocksSmoke(gridUid, grid, next))
                {
                    continue;
                }

                tiles.Add(next);
                _smokeFrontier.Enqueue((next, current.Distance + 1));
            }
        }

        return tiles;
    }

    private bool BlocksSmoke(EntityUid gridUid, MapGridComponent grid, Vector2i indices)
    {
        var anchored = _mapSystem.GetAnchoredEntities(gridUid, grid, indices);
        while (anchored.MoveNext(out var uid))
        {
            if (_tags.HasTag(uid.Value, SpreaderIgnoreTag) ||
                !_physicsQ.TryComp(uid.Value, out var body) ||
                !body.CanCollide ||
                !_fixturesQ.TryComp(uid.Value, out var fixtures))
            {
                continue;
            }

            foreach (var fixture in fixtures.Fixtures.Values)
            {
                if (fixture.Hard && (fixture.CollisionLayer & (int) CollisionGroup.Impassable) != 0)
                    return true;
            }
        }

        return false;
    }

    private void DrawPerimeterEffects(
        in OverlayDrawArgs args,
        EntityUid gridUid,
        MapGridComponent grid,
        HashSet<Vector2i> tiles,
        EntProtoId effect)
    {
        var rotation = _transform.GetWorldRotation(gridUid);
        foreach (var indices in tiles)
        {
            var edges = GetPerimeterEdges(tiles, indices);
            if (edges == XenoTelegraphPerimeterEdges.None)
                continue;

            DrawEffect(args, effect, _mapSystem.GridTileToWorldPos(gridUid, grid, indices), rotation, edges);
        }
    }

    private static XenoTelegraphPerimeterEdges GetPerimeterEdges(HashSet<Vector2i> tiles, Vector2i indices)
    {
        var edges = XenoTelegraphPerimeterEdges.None;
        foreach (var (offset, edge) in Cardinals)
        {
            if (!tiles.Contains(indices + offset))
                edges |= edge;
        }

        return edges;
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
        DrawTileFilled(args.WorldHandle, gridUid, grid, _tunnleableTileCache, GetColor(TunnelAllowedFillColor));
        DrawTileBorder(args.WorldHandle, gridUid, grid, _tunnleableTileCache, GetColor(TunnelAllowedOutlineColor));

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
        float range)
    {
        if (range <= 0f)
            return;

        if (!_mapSystem.TryFindGridAt(originMap, out _, out _))
            return;

        DrawBorderFromCircleRadius(args, originMap.Position, range, RangeCircleColor.WithAlpha(OutlineAlpha));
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

        DrawAimMarker(args, mousePos.Position);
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
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoScissorCutComponent scissors)
    {
        var direction = (mousePos.Position - originMap.Position).ToAngle() - Angle.FromDegrees(90);

        var box2 = Box2.CenteredAround(originMap.Position, new(1, scissors.Range)).Translated(new(0, (scissors.Range / 2) + 0.5f));
        var rot = new Box2Rotated(box2, direction, originMap.Position);
        var effect = _superEmpoweredQ.HasComp(player) ? scissors.TelegraphEffectEmpowered : scissors.TelegraphEffect;
        DrawBoxEffects(args, player, effect, rot, scissors.Range + 0.5f);
    }

    private void DrawHighGallop(
        in OverlayDrawArgs args,
        EntityUid player,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoHighGallopComponent gallop)
    {
        var direction = (mousePos.Position - originMap.Position).ToAngle() - Angle.FromDegrees(90);

        var box2 = Box2.CenteredAround(originMap.Position, new(gallop.Width, gallop.Height)).Translated(new(0, (gallop.Height / 2) + 0.5f));
        var rot = new Box2Rotated(box2, direction, originMap.Position);
        DrawBoxEffects(args, player, gallop.TelegraphEffect, rot);
    }

    private void DrawTailLash(
        in OverlayDrawArgs args,
        EntityUid player,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoTailLashComponent lash)
    {
        var direction = (mousePos.Position - originMap.Position).ToAngle() - Angle.FromDegrees(90);

        var box2 = Box2.CenteredAround(originMap.Position, new(lash.Width, lash.Height)).Translated(new(0, (lash.Height / 2) + 0.5f));
        var rot = new Box2Rotated(box2, direction, originMap.Position);
        DrawBoxEffects(args, player, lash.Effect, rot, lash.Width * lash.Height, CollisionGroup.MobMask);
    }

    private void DrawFlurry(
        in OverlayDrawArgs args,
        EntityUid player,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoFlurryComponent flurry)
    {
        var direction = (mousePos.Position - originMap.Position).ToAngle() - Angle.FromDegrees(90);

        var box2 = Box2.CenteredAround(originMap.Position, new(flurry.Range, 1)).Translated(new(0, 1f));
        var rot = new Box2Rotated(box2, direction, originMap.Position);
        DrawBoxEffects(args, player, flurry.TelegraphEffect, rot, flurry.Range + 0.5f);
    }

    private void DrawLeap(
        in OverlayDrawArgs args,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoLeapComponent leap)
    {
        var color = RangeCircleColor.WithAlpha(OutlineAlpha);
        var leapRange = leap.Range;
        var range = leapRange.Float();
        DrawBorderFromCircleRadius(args, originMap.Position, range, color);
        if (_preview.Throws.Count > 0)
        {
            DrawThrows(args);
            DrawCircles(args, AcidColor);
            return;
        }

        DrawAimMarker(args, ClampToRange(originMap, mousePos, range));
    }

    private void DrawCharge(
        in OverlayDrawArgs args,
        MapCoordinates originMap,
        MapCoordinates mousePos,
        XenoChargeComponent charge)
    {
        var color = RangeCircleColor.WithAlpha(OutlineAlpha);
        DrawBorderFromCircleRadius(args, originMap.Position, charge.Range, color);
        DrawAimMarker(args, ClampToRange(originMap, mousePos, charge.Range));
    }

    private void DrawLineEffects(
        in OverlayDrawArgs args,
        EntityUid player,
        EntityCoordinates fromCoordinates,
        MapCoordinates target,
        float range,
        EntProtoId effect)
    {
        var toCoordinates = _transform.ToCoordinates(player, target);
        var tiles = _line.DrawLine(fromCoordinates, toCoordinates, TimeSpan.Zero, range, out var blocker);
        if (tiles.Count == 0)
            return;

        var gridRotation = _transform.GetGrid(fromCoordinates) is { } grid
            ? _transform.GetWorldRotation(grid)
            : Angle.Zero;

        foreach (var tile in tiles)
        {
            if (tile.Coordinates.MapId != args.MapId)
                continue;

            DrawEffect(args, effect, tile.Coordinates.Position, gridRotation);
        }

        if (blocker != null && TryGetEntityTile(blocker.Value, out var blockerInfo))
        {
            DrawTileMarker(args.WorldHandle, blockerInfo, BlockerOutlineColor.WithAlpha(OutlineAlpha));
        }
    }

    private void DrawBoxEffects(
        in OverlayDrawArgs args,
        EntityUid player,
        EntProtoId effect,
        Box2Rotated box,
        float? range = null,
        CollisionGroup? collisionMask = null)
    {
        _cells.Clear();
        _xenoEffect.GetBoxCells(player, box, args.MapId, _cells, range, collisionMask);
        foreach (var cell in _cells)
        {
            DrawEffect(args, effect, cell.Position, box.Rotation);
        }
    }

    private void DrawEffect(
        in OverlayDrawArgs args,
        EntProtoId effect,
        Vector2 position,
        Angle rotation,
        XenoTelegraphPerimeterEdges edges = XenoTelegraphPerimeterEdges.None)
    {
        if (!TryGetEffectSprite(effect, out var sprite, edges))
            return;

        var eyeRotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        _sprite.RenderSprite(sprite, args.WorldHandle, eyeRotation, rotation, position);

        // RenderSprite leaves its transform on the handle
        args.WorldHandle.SetTransform(Matrix3x2.Identity);
    }

    private bool TryGetEffectSprite(
        EntProtoId effect,
        out Entity<SpriteComponent> sprite,
        XenoTelegraphPerimeterEdges edges = XenoTelegraphPerimeterEdges.None)
    {
        sprite = default;
        var key = (effect, edges, _preview.Ready);
        if (!_effectSprites.TryGetValue(key, out var uid) || !_ents.EntityExists(uid))
        {
            if (!_prototypes.HasIndex(effect))
                return false;

            // nullspace templates for RenderSprite, kept until the overlay is removed
            uid = _ents.Spawn(effect, MapCoordinates.Nullspace);
            _ents.RemoveComponent<TimedDespawnComponent>(uid);
            _effectSprites[key] = uid;

            if (edges != XenoTelegraphPerimeterEdges.None && _spriteQ.TryComp(uid, out var perimeter))
                _sprite.LayerSetRsiState((uid, perimeter), XenoTelegraphPerimeterLayers.Base, PerimeterStates[(int) edges]);

            if (!_preview.Ready && _spriteQ.TryComp(uid, out var unready))
                SetUnready((uid, unready));
        }

        if (!_spriteQ.TryComp(uid, out var comp))
            return false;

        sprite = (uid, comp);
        return true;
    }

    private void SetUnready(Entity<SpriteComponent> sprite)
    {
        _sprite.SetColor(sprite.AsNullable(), Color.White.WithAlpha(sprite.Comp.Color.A));
        for (var i = 0; i < sprite.Comp.AllLayers.Count(); i++)
        {
            sprite.Comp.LayerSetShader(i, XenoOverlayDrawing.GreyscaleShader);
        }
    }

    private Color GetColor(Color color)
    {
        return _preview.Ready ? color : XenoAbilityPreviewSystem.UnreadyColor.WithAlpha(color.A);
    }

    public void ClearEffectSprites()
    {
        foreach (var uid in _effectSprites.Values)
        {
            _ents.QueueDeleteEntity(uid);
        }

        _effectSprites.Clear();
    }

    private void DrawBorderFromCircleRadius(in OverlayDrawArgs args, Vector2 center, float radius, Color color)
    {
        XenoOverlayDrawing.DrawDashedCircle(args.WorldHandle, center, radius, GetColor(color));
    }

    private void DrawAimMarker(in OverlayDrawArgs args, Vector2 position, SpriteSpecifier.Rsi? marker = null, Color? modulate = null)
    {
        if (!_preview.Ready)
        {
            marker = TintedAimMarker;
            modulate = XenoAbilityPreviewSystem.UnreadyColor;
        }

        var frames = _sprite.GetState(marker ?? AimMarker).GetFrames(RsiDirection.South);
        if (frames.Length == 0)
            return;

        var eyeRotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        var quad = new Box2Rotated(Box2.CenteredAround(position, Vector2.One), -eyeRotation, position);
        args.WorldHandle.DrawTextureRect(frames[^1], quad, modulate);
    }

    private static Vector2 ClampToRange(MapCoordinates origin, MapCoordinates target, float range)
    {
        var direction = target.Position - origin.Position;
        return direction.Length() > range
            ? origin.Position + direction.Normalized() * range
            : target.Position;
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

    private HashSet<Vector2i> GetSquareTiles(Vector2i center, int radius)
    {
        _tiles.Clear();
        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                _tiles.Add(center + new Vector2i(x, y));
            }
        }

        return _tiles;
    }

    private void DrawAcidMineSquare(
        in OverlayDrawArgs args,
        EntityUid player,
        MapCoordinates mousePos,
        TileInfo center,
        XenoAcidMineComponent acidMine)
    {
        var tiles = GetSquareTiles(center.Indices, acidMine.AcidMineRadius);
        var mine = new Entity<XenoAcidMineComponent>(player, acidMine);
        if (!_acidMine.IsInRange(mine, mousePos) || !_acidMine.HasLineOfSight(mine, mousePos))
        {
            DrawPerimeterEffects(args, center.GridUid, center.Grid, tiles, InvalidPerimeter);
            return;
        }

        if (GetAcidBlastTelegraph(acidMine.Empowered ? acidMine.EmpoweredBlastProto : acidMine.BlastProto) is not { } telegraph ||
            !TryGetEffectSprite(telegraph, out var sprite))
        {
            return;
        }

        _sprite.LayerSetAutoAnimated(sprite.AsNullable(), 0, false);
        _sprite.LayerSetAnimationTime(sprite.AsNullable(), 0, AcidMineFrameTime);

        var rotation = _transform.GetWorldRotation(center.GridUid);
        foreach (var tile in tiles)
        {
            DrawEffect(args, telegraph, _mapSystem.GridTileToWorldPos(center.GridUid, center.Grid, tile), rotation);
        }
    }

    private EntProtoId GetBombardPerimeter(XenoBombardComponent bombard)
    {
        if (_prototypes.TryIndex<EntityPrototype>(bombard.Projectile, out var projectileProto) &&
            projectileProto.TryComp<XenoBombardPreviewComponent>(out var preview, _componentFactory))
        {
            return preview.Perimeter;
        }

        return bombard.DefaultPreviewPerimeter;
    }

    private EntProtoId? GetAcidBlastTelegraph(EntProtoId blast)
    {
        if (_prototypes.TryIndex<EntityPrototype>(blast, out var blastProto) &&
            blastProto.TryComp<XenoAcidBlastComponent>(out var blastComp, _componentFactory))
        {
            return blastComp.TelegraphEffect;
        }

        return null;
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
        _markerTiles.Clear();
        _markerTiles.Add(info.Indices);
        DrawTileBorder(handle, info.GridUid, info.Grid, _markerTiles, color);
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

    private MapCoordinates AdjustProjectileImpact(EntProtoId projectile, MapCoordinates origin, MapCoordinates impact)
    {
        if (_prototypes.TryIndex<EntityPrototype>(projectile, out var projectileProto) &&
            projectileProto.TryComp<SpawnOnTerminateComponent>(out var spawn, _componentFactory) &&
            spawn.SpawnOffset != 0f)
        {
            var delta = impact.Position - origin.Position;
            if (delta.LengthSquared() > 0f)
                return impact.Offset(delta.Normalized() * spawn.SpawnOffset);
        }

        return impact;
    }

    private static void DrawEdge(DrawingHandleWorld handle, Vector2 from, Vector2 to, Color color)
    {
        XenoOverlayDrawing.DrawSegment(handle, from, to, color, OutlineThickness);
    }

    private readonly record struct TileInfo(EntityUid GridUid, MapGridComponent Grid, Vector2i Indices);
}
