using System.Numerics;
using Content.Client.Resources;
using Content.Client.Weather;
using Content.Shared._RMC14.Weather;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Shared.Enums;
using Robust.Shared.Graphics;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._RMC14.Weather;

public sealed partial class RMCWeatherFullscreenOverlay : Overlay
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private ILightManager _light = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceCache _resourceCache = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly ProtoId<ShaderPrototype> WeatherShader = "RMCWeatherPersonalOverlay";
    private static readonly ProtoId<ShaderPrototype> PolarAccumulationShader = "RMCPolarAccumulation";

    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(0.1);

    private readonly EntityLookupSystem _lookup;
    private readonly SharedMapSystem _map;
    private readonly RMCWeatherSystem _rmcWeather;
    private readonly WeatherSystem _weather;
    private readonly SharedTransformSystem _xform;

    private readonly Texture _noiseTexture;
    private readonly ShaderInstance _shader;
    private readonly ShaderInstance _polarAccumShader;
    private List<Entity<MapGridComponent>> _grids = new();
    private readonly Dictionary<(EntityUid Grid, Vector2i Index), float> _densityCache = new();
    private readonly HashSet<Entity<RMCBlockWeatherComponent>> _rmcWeatherBlockers = new();
    private TimeSpan _cacheClearAt = TimeSpan.Zero;
    private IRenderTexture? _mask;
    private IRenderTexture? _maskBlurBuffer;
    private IRenderTexture? _weatherAccumulation;
    private List<EntityUid> _blockersToRampUp = new();
    private Dictionary<EntityUid, float> _blockerDraws = new();

    private Vector2 _noise1Offset;
    private Vector2 _noise2Offset;

    private const float MaskBlur = 16f;
    // Extra tiles drawn past the edge of the screen, so that the mask blur doesn't always fade to black on the screen edge
    private const float MaskMargin = 1f;

    // The mask is rendered at 1/MaskDownscale of the viewport size on each axis.
    private const int MaskDownscale = 4;

    // Polar rain map: one column per direction, one row per distance. PolarRows must match POLAR_ROWS in both shaders.
    private const int PolarWidth = 512;
    private const int PolarRows = 32;
    private const float MaxRainTiles = 16f;

    private const float WeatherBlockerRampSeconds = 0.5f;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    public RMCWeatherFullscreenOverlay()
    {
        IoCManager.InjectDependencies(this);
        _lookup = _entMan.System<EntityLookupSystem>();
        _map = _entMan.System<SharedMapSystem>();
        _rmcWeather = _entMan.System<RMCWeatherSystem>();
        _weather = _entMan.System<WeatherSystem>();
        _xform = _entMan.System<SharedTransformSystem>();

        _noiseTexture = _resourceCache.GetTexture("/Textures/_RMC14/Noise/perlin_noise.png");
        _shader = _proto.Index(WeatherShader).InstanceUnique();
        _polarAccumShader = _proto.Index(PolarAccumulationShader).InstanceUnique();

        ZIndex = 3;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return args.Viewport.Eye != null
            && _rmcWeather.GetWeatherStrength(args.MapUid) > 0f
            && _rmcWeather.GetMapWeatherOverlayData(args.MapUid) != null;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        var weatherStrength = _rmcWeather.GetWeatherStrength(args.MapUid);
        if (weatherStrength <= 0f)
            return;

        var overlayData = _rmcWeather.GetMapWeatherOverlayData(args.MapUid);
        if (overlayData == null)
            return;

        var handle = args.WorldHandle;
        var viewport = args.Viewport;
        var eye = viewport.Eye!;

        var now = _timing.RealTime;
        if (now >= _cacheClearAt)
        {
            _densityCache.Clear();
            _cacheClearAt = now + CacheLifetime;
        }

        var maskSize = new Vector2i(
            Math.Max(1, viewport.Size.X / MaskDownscale),
            Math.Max(1, viewport.Size.Y / MaskDownscale));

        if (_mask == null || _maskBlurBuffer == null || _mask.Size != maskSize)
        {
            _mask?.Dispose();
            _maskBlurBuffer?.Dispose();

            _mask = _clyde.CreateRenderTarget(
                maskSize,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8),
                new TextureSampleParameters { Filter = true },
                "rain-mask");

            // Scratch buffer for BlurRenderTarget; must match the mask's properties.
            _maskBlurBuffer = _clyde.CreateRenderTarget(
                maskSize,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8),
                new TextureSampleParameters { Filter = true },
                "rain-mask-blur-buffer");
        }

        if (_weatherAccumulation == null)
        {
            _weatherAccumulation = _clyde.CreateRenderTarget(
                new Vector2i(PolarWidth, PolarRows),
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8),
                new TextureSampleParameters { Filter = true, WrapMode = TextureWrapMode.Repeat },
                "weather-accumulation");
        }

        // Pass 1: Create a mask that represents how much "rain" is present at each pixel.
        // Tiles of rain draw white on the mask. White is drawn larger than the tile itself
        // but then blurred to reduce artifacting and sharp edges on tile borders.
        var worldBounds = args.WorldBounds;
        var worldAABB = args.WorldAABB;
        var mapId = args.MapId;

        var invMatrix = viewport.GetWorldToLocalMatrix();
        var toMask = Matrix3x2.Multiply(invMatrix, Matrix3x2.CreateScale(1f / MaskDownscale));

        var anyRain = false;

        handle.RenderInRenderTarget(_mask, () =>
        {
            _grids.Clear();
            _map.FindGridsIntersecting(mapId, worldBounds, ref _grids);

            // draw from biggest to smallest grid
            _grids.Sort((a, b) => b.Comp.ChunkCount.CompareTo(a.Comp.ChunkCount));

            foreach (var grid in _grids)
            {
                var gridWorld = _xform.GetWorldMatrix(grid.Owner);
                handle.SetTransform(Matrix3x2.Multiply(gridWorld, toMask));

                // For grids that AREN'T the biggest grid, first draw black on non-raining tiles to "erase" rain
                if (grid != _grids[0])
                {
                    foreach (var tile in _map.GetTilesIntersecting(grid.Owner, grid.Comp, worldAABB.Enlarged(MaskMargin)))
                    {
                        if (GetCachedDensity(grid, tile.GridIndices, mapId, gridWorld) * weatherStrength < 0.001f)
                            handle.DrawRect(Box2.FromDimensions(tile.GridIndices - new Vector2(0.01f), Vector2.One * 1.02f), Color.Black);
                    }
                }

                // Then draw white to re-color tiles that should be raining based on our grid.
                // If this is the largest grid it only does this part.
                foreach (var tile in _map.GetTilesIntersecting(grid.Owner, grid.Comp, worldAABB.Enlarged(MaskMargin)))
                {
                    var density = GetCachedDensity(grid, tile.GridIndices, mapId, gridWorld) * weatherStrength;

                    if (density < 0.001f)
                        continue;

                    anyRain = true;
                    handle.DrawRect(Box2.FromDimensions(tile.GridIndices - new Vector2(0.25f, 0.25f), Vector2.One * 1.5f),
                        new Color(density, density, density, 1f));
                }
            }

            // lastly, if the player is inside a weather blocker, erase rain that's inside that blocker.
            if (_player.LocalEntity is { } player &&
                _entMan.TryGetComponent(player, out TransformComponent? playerXform) &&
                playerXform.MapID == mapId)
            {
                var playerPos = _xform.GetMapCoordinates(player, playerXform).Position;

                _rmcWeatherBlockers.Clear();
                _lookup.GetEntitiesIntersecting(mapId, worldAABB, _rmcWeatherBlockers, LookupFlags.Static | LookupFlags.Approximate);
                handle.SetTransform(toMask);

                _blockersToRampUp.Clear();

                foreach (var blocker in _rmcWeatherBlockers)
                {
                    var uid = blocker.Owner;
                    if (!_entMan.TryGetComponent(uid, out TransformComponent? xform) ||
                        xform.MapID != mapId)
                    {
                        continue;
                    }

                    var roofBounds = _lookup.GetAABBNoContainer(uid,
                        _xform.GetWorldPosition(xform),
                        _xform.GetWorldRotation(xform));

                    if (roofBounds.Contains(playerPos))
                    {
                        _blockersToRampUp.Add(blocker);
                    }
                }

                UpdateAndDrawBlockers(handle, _blockersToRampUp);
            }
        }, Color.Black);

        if (!anyRain)
            return;

        if (MaskBlur > 0f)
            _clyde.BlurRenderTarget(viewport, _mask, _maskBlurBuffer!, eye, MaskBlur / MaskDownscale);

        // Pass 2: Accumulate weather into the accumulation texture
        var eyePos = eye.Position.Position;
        var eyeLocal = viewport.WorldToLocal(eyePos);
        var oneTileLocal = viewport.WorldToLocal(eyePos + Vector2.UnitX);
        var pixelsPerTile = (oneTileLocal - eyeLocal).Length();

        var size = (Vector2)viewport.Size;
        var eyeUv = eyeLocal / size;
        eyeUv.Y = 1f - eyeUv.Y; // WorldToLocal is top-left origin, GL texture space is bottom-left.

        var axisX = viewport.WorldToLocal(eyePos + Vector2.UnitX) - eyeLocal;
        var axisY = viewport.WorldToLocal(eyePos + Vector2.UnitY) - eyeLocal;
        axisX.Y = -axisX.Y; // local is y-down; the shader works y-up
        axisY.Y = -axisY.Y;
        // World offset (tiles) -> screen offset (pixels). Used by pass 2 to walk a ray through the mask.
        var worldToScreenX = new Vector2(axisX.X, axisY.X);
        var worldToScreenY = new Vector2(axisX.Y, axisY.Y);
        var det = axisX.X * axisY.Y - axisX.Y * axisY.X;
        var invDet = MathF.Abs(det) > 0.000001f ? 1f / det : 0f;
        var screenToWorldX = new Vector2(axisY.Y, -axisY.X) * invDet;
        var screenToWorldY = new Vector2(-axisX.Y, axisX.X) * invDet;

        // The polar map has to reach the farthest corner of the screen from the eye, plus a little margin.
        var farX = MathF.Max(eyeLocal.X, size.X - eyeLocal.X);
        var farY = MathF.Max(eyeLocal.Y, size.Y - eyeLocal.Y);
        var maxDist = MathF.Sqrt(farX * farX + farY * farY) / MathF.Max(pixelsPerTile, 0.0001f) + 0.5f;

        var fovDrawn = _light.Enabled && _light.DrawHardFov && viewport.Eye is { DrawFov: true, DrawLight: true };
        var fovTarget = viewport.FovRenderTarget;

        _polarAccumShader.SetParameter("mask", _mask.Texture);
        _polarAccumShader.SetParameter("fovEnabled", fovDrawn ? 1f : 0f);
        if (fovTarget != null)
            _polarAccumShader.SetParameter("fovMask", fovTarget.Texture);
        _polarAccumShader.SetParameter("eyeUV", eyeUv);
        _polarAccumShader.SetParameter("viewSize", size);
        _polarAccumShader.SetParameter("worldToScreenX", worldToScreenX);
        _polarAccumShader.SetParameter("worldToScreenY", worldToScreenY);
        _polarAccumShader.SetParameter("polarWidth", (float)PolarWidth);
        _polarAccumShader.SetParameter("maxDist", maxDist);
        _polarAccumShader.SetParameter("maxRainTiles", MaxRainTiles * weatherStrength);

        handle.RenderInRenderTarget(_weatherAccumulation, () =>
        {
            handle.SetTransform(Matrix3x2.Identity);
            handle.UseShader(_polarAccumShader);
            handle.DrawRect(new Box2(Vector2.Zero, new Vector2(PolarWidth, PolarRows)), Color.White);
            handle.UseShader(null);
        }, Color.Black);

        // Pass 3: Apply weather shader based on accumulated weather mask and the FOV texture.
        var dt = (float)_timing.FrameTime.TotalSeconds;
        AdvanceNoise(ref _noise1Offset, overlayData.NoiseLayer1, dt, pixelsPerTile, screenToWorldX, screenToWorldY);
        AdvanceNoise(ref _noise2Offset, overlayData.NoiseLayer2, dt, pixelsPerTile, screenToWorldX, screenToWorldY);


        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("weatherMask", _weatherAccumulation.Texture);
        _shader.SetParameter("weatherMaskWidth", (float)PolarWidth);
        _shader.SetParameter("maxDist", maxDist);
        _shader.SetParameter("maxRainTiles", MaxRainTiles * weatherStrength);

        _shader.SetParameter("fovEnabled", fovDrawn ? 1f : 0f);
        if (fovTarget != null)
            _shader.SetParameter("fovMask", fovTarget.Texture);

        _shader.SetParameter("eyeUV", eyeUv);
        _shader.SetParameter("eyeWorld", eyePos);
        _shader.SetParameter("viewSize", size);
        _shader.SetParameter("pixelsPerTile", pixelsPerTile);
        _shader.SetParameter("screenToWorldX", screenToWorldX);
        _shader.SetParameter("screenToWorldY", screenToWorldY);

        _shader.SetParameter("startObscurationTiles", overlayData.ObscurationStartDistance);
        _shader.SetParameter("fullObscurationTiles", overlayData.ObscurationMaxDistance);
        _shader.SetParameter("maxBlurPx", overlayData.BlurStrength);
        _shader.SetParameter("maxWobblePx", overlayData.WobbleStrength);

        _shader.SetParameter("tintColor", overlayData.TintColor ?? Color.Black);
        _shader.SetParameter("tintStartTiles", overlayData.TintStartDistance);
        _shader.SetParameter("tintEndTiles", overlayData.TintMaxDistance);
        _shader.SetParameter("tintFactor", overlayData.MaxTintFactor);

        _shader.SetParameter("noiseTexture", _noiseTexture);
        _shader.SetParameter("noiseScale1", MathF.Max(overlayData.NoiseLayer1?.Scale ?? 1f, 0.01f));
        _shader.SetParameter("noiseOffset1", _noise1Offset);
        _shader.SetParameter("noiseStrength1", overlayData.NoiseLayer1?.Strength ?? 0f);
        _shader.SetParameter("noiseScale2", MathF.Max(overlayData.NoiseLayer2?.Scale ?? 1f, 0.01f));
        _shader.SetParameter("noiseOffset2", _noise2Offset);
        _shader.SetParameter("noiseStrength2", overlayData.NoiseLayer2?.Strength ?? 0f);

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(_shader);
        handle.DrawRect(worldBounds, Color.White);
        handle.UseShader(null);
    }

    /// <summary>
    /// Moves a noise layer's scroll position forward by one frame.
    /// </summary>
    private static void AdvanceNoise(
        ref Vector2 offset,
        RMCWeatherNoiseLayerData? layer,
        float dt,
        float pixelsPerTile,
        Vector2 screenToWorldX,
        Vector2 screenToWorldY)
    {
        if (layer == null)
            return;

        var scale = MathF.Max(layer.Scale, 0.01f);

        // The velocity is in tiles per second. If it is relative to the screen, rotate it into
        // world space using the screen -> world basis.
        var velocity = layer.Velocity;
        if (layer.RotatesWithCamera)
        {
            var screenVelocityPx = layer.Velocity * pixelsPerTile;
            velocity = new Vector2(
                Vector2.Dot(screenToWorldX, screenVelocityPx),
                Vector2.Dot(screenToWorldY, screenVelocityPx));
        }

        offset = offset + velocity * dt;
        offset = new Vector2(offset.X % scale, offset.Y % scale);
    }

    private float GetCachedDensity(Entity<MapGridComponent> grid, Vector2i index, MapId mapId, Matrix3x2 gridWorld)
    {
        var key = (grid.Owner, index);
        if (!_densityCache.TryGetValue(key, out var density))
        {
            density = GetRainDensity(grid, index, mapId, gridWorld);
            _densityCache[key] = density;
        }

        return density;
    }

    /// <summary>
    /// Returns 1 if the tile can have rain, 0 otherwise.
    /// </summary>
    private float GetRainDensity(Entity<MapGridComponent> grid, Vector2i index, MapId mapId, Matrix3x2 gridWorld)
    {
        if (_map.TryGetTileRef(grid, grid, index, out var tile) &&
            _weather.CanWeatherAffect(grid, grid, tile))
        {
            var worldCenter = Vector2.Transform(new Vector2(index.X + 0.5f, index.Y + 0.5f), gridWorld);
            return _rmcWeather.IsRMCWeatherBlocked(mapId, worldCenter) ? 0f : 1f;
        }

        return 0f;
    }

    /// <summary>
    /// Blockers the player is under hide weather, but to prevent "pop-in" the blocker effects are ramped up and down.
    /// This function updates the ramp and draws the blockers onto the mask.
    /// </summary>
    /// <param name="handle">drawing handle</param>
    /// <param name="blockerToRampUp">which blocker is getting ramped up instead of down, if any.</param>
    private void UpdateAndDrawBlockers(DrawingHandleWorld handle, List<EntityUid> blockersToRampUp)
    {
        foreach (var blocker in blockersToRampUp)
        {
            _blockerDraws.TryAdd(blocker, 0);
        }

        var dt = (float)_timing.FrameTime.TotalSeconds / WeatherBlockerRampSeconds;

        foreach (var (blocker, value) in _blockerDraws)
        {
            var change = blockersToRampUp.Contains(blocker) ? dt : -dt;
            var newValue = Math.Clamp(_blockerDraws[blocker] + change, 0f, 1f);
            if (newValue <= 0f)
                _blockerDraws.Remove(blocker);
            else
            {
                _blockerDraws[blocker] = newValue;

                if (!_entMan.TryGetComponent(blocker, out TransformComponent? xform))
                    continue;

                var roofBounds = _lookup.GetAABBNoContainer(blocker,
                    _xform.GetWorldPosition(xform),
                    _xform.GetWorldRotation(xform));

                handle.DrawRect(roofBounds, new Color(0f, 0f, 0f, newValue));
            }
        }
    }

    protected override void DisposeBehavior()
    {
        base.DisposeBehavior();
        _mask?.Dispose();
        _mask = null;
        _maskBlurBuffer?.Dispose();
        _maskBlurBuffer = null;
        _densityCache.Clear();
    }
}
