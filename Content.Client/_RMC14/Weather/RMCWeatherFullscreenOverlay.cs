using System.Numerics;
using Content.Client.Resources;
using Content.Client.Weather;
using Content.Shared._RMC14.Weather;
using Content.Shared.Weather;
using Robust.Client.Graphics;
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
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private IResourceCache _resourceCache = default!;
    [Dependency] private IGameTiming _timing = default!;

    private static readonly ProtoId<ShaderPrototype> WeatherShader = "RMCWeatherPersonalOverlay";

    // How often cached per-tile densities are thrown away and recomputed.
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromSeconds(0.5);

    private readonly EntityLookupSystem _lookup = default!;
    private readonly SharedMapSystem _map;
    private readonly WeatherSystem _weather;
    private readonly SharedTransformSystem _xform;

    private readonly Texture _noiseTexture;
    private readonly ShaderInstance _shader;
    private List<Entity<MapGridComponent>> _grids = new();
    private readonly HashSet<Entity<RMCBlockWeatherComponent>> _weatherBlockers = new();
    private readonly Dictionary<(EntityUid Grid, Vector2i Index), float> _densityCache = new();
    private readonly Dictionary<(EntityUid Grid, Vector2i Index), bool> _openCache = new();
    private TimeSpan _cacheClearAt = TimeSpan.Zero;
    private IRenderTexture? _mask;
    private IRenderTexture? _maskBlurBuffer;

    // Tuning knobs
    public float StartObscurationTiles = 3f; // tiles of full-density rain before the effect begins
    public float FullObscurationTiles = 7f; // tiles of full-density rain needed for max strength
    public float MaxBlurPx = 20f;
    public float MaxWobblePx = 1f;
    public float TintStartTiles = 4f;  // tiles of full-density rain before tinting begins
    public float TintEndTiles = 12f;    // tiles of full-density rain at which tinting is at its maximum
    public float TintAmount = 1f;    // tint strength at its maximum: 0 = none, 1 = fully the tint color

    // Tint noise: two independent layers that vary the brightness of the tint so it is not a flat color.
    // Different scales and directions keep the pattern from moving as a single blob.
    public NoiseLayer TintNoise1 = new()
    {
        Strength = 0.3f,                  // 0 = none, 0.3 = brightness varies by up to +/-30%
        Scale = 16f,                      // tiles per repeat of the noise texture; larger = bigger blotches
        Velocity = new Vector2(-0.2f, -1.2f), // tiles per second (x right, y up); this is down-left
        RotatesWithCamera = true,         // true: direction is relative to the screen; false: fixed in world space
    };

    public NoiseLayer TintNoise2 = new()
    {
        Strength = 0.2f,
        Scale = 7f,
        Velocity = new Vector2(-0.9f, -1.6f), // mostly down, a little left
        RotatesWithCamera = true,
    };

    public float MaskBlur = 25f;        // blur applied to the rain mask before use (0 = off); larger = softer tile edges

    // Extra tiles drawn past the screen edge so the blur doesn't fade the mask near the borders.
    private const float MaskMargin = 2f;

    // The mask is rendered at 1/MaskDownscale of the viewport size on each axis. It is blurred and
    // sampled with linear filtering anyway, so full resolution is wasted work.
    private const int MaskDownscale = 4;

    public float OccludedRainDensity = 1f; // rain density assumed inside FOV-occluded areas for tinting (0 = none, 1 = full)
    public Color Tint = new(0.24f, 0.27f, 0.42f); // dark bluish gray

    /// <summary>
    ///     Settings for one layer of scrolling noise.
    /// </summary>
    public sealed class NoiseLayer
    {
        public float Strength;
        public float Scale = 16f;
        public Vector2 Velocity;
        public bool RotatesWithCamera = true;

        /// <summary>
        ///     Runtime scroll position in world tiles. Integrated each frame on the CPU so that changing
        ///     the velocity (or the camera rotating) never makes the noise jump.
        /// </summary>
        public Vector2 Offset;
    }

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    public RMCWeatherFullscreenOverlay()
    {
        IoCManager.InjectDependencies(this);
        _lookup = _entMan.System<EntityLookupSystem>();
        _map = _entMan.System<SharedMapSystem>();
        _weather = _entMan.System<WeatherSystem>();
        _xform = _entMan.System<SharedTransformSystem>();

        _noiseTexture = _resourceCache.GetTexture("/Textures/_RMC14/Noise/perlin_noise.png");
        _shader = _proto.Index<ShaderPrototype>(WeatherShader).InstanceUnique();

        ZIndex = 3;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
        => args.Viewport.Eye != null;

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        // No active weather on this map: nothing to draw, no mask pass, no shader pass.
        var weatherAlpha = GetWeatherAlpha(args.MapUid);
        if (weatherAlpha <= 0f)
            return;

        var handle = args.WorldHandle;
        var viewport = args.Viewport;
        var eye = viewport.Eye!;

        // Periodically drop cached densities so roofs/blockers changing are picked up.
        var now = _timing.RealTime;
        if (now >= _cacheClearAt)
        {
            _densityCache.Clear();
            _openCache.Clear();
            _cacheClearAt = now + CacheLifetime;
        }

        // Non-sRGB format so the stored density stays linear.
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
                new TextureSampleParameters { Filter = true }, // linear filter softens tile edges
                "rain-mask");

            // Scratch buffer for BlurRenderTarget; must match the mask's properties.
            _maskBlurBuffer = _clyde.CreateRenderTarget(
                maskSize,
                new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8),
                new TextureSampleParameters { Filter = true },
                "rain-mask-blur-buffer");
        }

        // Pass 1: draw every raining tile as a grey quad into the mask.
        var worldBounds = args.WorldBounds;
        var worldAABB = args.WorldAABB;
        var mapId = args.MapId;

        // Inside the render target, transforms are in the target's pixel space, so grid-space
        // quads must be taken world -> viewport-local as well.
        var invMatrix = viewport.GetWorldToLocalMatrix();

        // ...and then scaled down to the mask's lower resolution.
        var toMask = Matrix3x2.Multiply(invMatrix, Matrix3x2.CreateScale(1f / MaskDownscale));

        var anyRain = false;

        handle.RenderInRenderTarget(_mask, () =>
        {
            _grids.Clear();
            _map.FindGridsIntersecting(mapId, worldBounds, ref _grids);

            foreach (var grid in _grids)
            {
                var gridWorld = _xform.GetWorldMatrix(grid.Owner);
                handle.SetTransform(Matrix3x2.Multiply(gridWorld, toMask));

                foreach (var tile in _map.GetTilesIntersecting(grid.Owner, grid.Comp, worldAABB.Enlarged(MaskMargin)))
                {
                    var key = (grid.Owner, tile.GridIndices);
                    if (!_densityCache.TryGetValue(key, out var baseDensity))
                    {
                        baseDensity = GetRainDensity(grid, tile.GridIndices, mapId, gridWorld);
                        _densityCache[key] = baseDensity;
                    }

                    var d = weatherAlpha * baseDensity;
                    if (d <= 0f)
                        continue;

                    anyRain = true;
                    handle.DrawRect(Box2.FromDimensions(tile.GridIndices, Vector2.One),
                        new Color(d, d, d, 1f));
                }
            }
        }, Color.Black);

        // No rain in view: leave the screen completely untouched.
        if (!anyRain)
            return;

        // Soften the tile edges of the mask. Blurs _mask in place, using the buffer for the intermediate pass.
        if (MaskBlur > 0f)
            _clyde.BlurRenderTarget(viewport, _mask, _maskBlurBuffer!, eye, MaskBlur / MaskDownscale);

        // Pass 2: fullscreen post-process.
        var eyePos = eye.Position.Position;
        var eyeLocal = viewport.WorldToLocal(eyePos);
        var oneTileLocal = viewport.WorldToLocal(eyePos + Vector2.UnitX);
        var pixelsPerTile = (oneTileLocal - eyeLocal).Length();

        var size = (Vector2)viewport.Size;
        var eyeUv = eyeLocal / size;
        eyeUv.Y = 1f - eyeUv.Y; // WorldToLocal is top-left origin, GL texture space is bottom-left.
                                // If the effect looks mirrored vertically, remove this line.

        // Screen -> world basis. The shader gets two rows that turn a screen-pixel offset from the eye
        // (y up, like the shader's own coordinates) into a world offset in tiles. Built from where the
        // world axes land on screen, so it stays correct if the camera is rotated.
        var axisX = viewport.WorldToLocal(eyePos + Vector2.UnitX) - eyeLocal; // where world +X points on screen
        var axisY = viewport.WorldToLocal(eyePos + Vector2.UnitY) - eyeLocal; // where world +Y points on screen
        axisX.Y = -axisX.Y; // local is y-down; the shader works y-up
        axisY.Y = -axisY.Y;
        var det = axisX.X * axisY.Y - axisX.Y * axisY.X;
        var invDet = MathF.Abs(det) > 0.000001f ? 1f / det : 0f;
        var screenToWorldX = new Vector2(axisY.Y, -axisY.X) * invDet;
        var screenToWorldY = new Vector2(-axisX.Y, axisX.X) * invDet;

        // Advance both tint noise layers.
        var dt = (float)_timing.FrameTime.TotalSeconds;
        AdvanceNoise(TintNoise1, dt, pixelsPerTile, screenToWorldX, screenToWorldY);
        AdvanceNoise(TintNoise2, dt, pixelsPerTile, screenToWorldX, screenToWorldY);

        var fovDrawn = _light.Enabled && _light.DrawHardFov && viewport.Eye is { DrawFov: true, DrawLight: true };
        _shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
        _shader.SetParameter("mask", _mask.Texture);

        var fovTarget = viewport.FovRenderTarget;
        // FovRenderTarget is a polar distance map, sampled by angle in the shader.
        _shader.SetParameter("fovEnabled", fovDrawn ? 1f : 0f);
        if (fovTarget != null)
            _shader.SetParameter("fovMask", fovTarget.Texture);
        _shader.SetParameter("eyeUV", eyeUv);
        _shader.SetParameter("eyeWorld", eyePos);
        _shader.SetParameter("viewSize", size);
        _shader.SetParameter("pixelsPerTile", pixelsPerTile);
        _shader.SetParameter("screenToWorldX", screenToWorldX);
        _shader.SetParameter("screenToWorldY", screenToWorldY);
        _shader.SetParameter("startObscurationTiles", StartObscurationTiles);
        _shader.SetParameter("fullObscurationTiles", FullObscurationTiles);
        _shader.SetParameter("maxBlurPx", MaxBlurPx);
        _shader.SetParameter("maxWobblePx", MaxWobblePx);
        _shader.SetParameter("tintColor", Tint);
        _shader.SetParameter("tintStartTiles", TintStartTiles);
        _shader.SetParameter("tintEndTiles", TintEndTiles);
        _shader.SetParameter("tintAmount", TintAmount);
        _shader.SetParameter("occludedDensity", weatherAlpha * OccludedRainDensity);
        _shader.SetParameter("noiseTexture", _noiseTexture);
        _shader.SetParameter("noiseScale1", MathF.Max(TintNoise1.Scale, 0.01f));
        _shader.SetParameter("noiseOffset1", TintNoise1.Offset);
        _shader.SetParameter("noiseStrength1", TintNoise1.Strength);
        _shader.SetParameter("noiseScale2", MathF.Max(TintNoise2.Scale, 0.01f));
        _shader.SetParameter("noiseOffset2", TintNoise2.Offset);
        _shader.SetParameter("noiseStrength2", TintNoise2.Strength);

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(_shader);
        handle.DrawRect(worldBounds, Color.White);
        handle.UseShader(null);
    }

    /// <summary>
    ///     Moves a noise layer's scroll position forward by one frame.
    /// </summary>
    private static void AdvanceNoise(
        NoiseLayer layer,
        float dt,
        float pixelsPerTile,
        Vector2 screenToWorldX,
        Vector2 screenToWorldY)
    {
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

        var offset = layer.Offset + velocity * dt;
        layer.Offset = new Vector2(offset.X % scale, offset.Y % scale);
    }

    /// <summary>
    ///     Base rain density for a tile, 0 (none) to 1 (heavy), before the weather fade is applied.
    ///     Results are cached per tile, so this can afford to be a little expensive.
    /// </summary>
    private float GetRainDensity(
        Entity<MapGridComponent> grid,
        Vector2i index,
        MapId mapId,
        Matrix3x2 gridWorld)
    {
        if (IsOpenToRain(grid, index, mapId, gridWorld))
            return 1f;

        // A wall has no rain of its own, but it should not read as a gap in the rain. If it touches
        // rain, count it as raining so the tint and blur don't pause for the wall's tile.
        if (!IsWall(grid, index))
            return 0f;

        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0)
                    continue;

                if (IsOpenToRain(grid, new Vector2i(index.X + dx, index.Y + dy), mapId, gridWorld))
                    return 1f;
            }
        }

        return 0f;
    }

    /// <summary>
    ///     Whether weather can actually fall on this tile: not covered, and not under a weather blocker.
    ///     Cached per tile, since neighbors are checked repeatedly by <see cref="GetRainDensity"/>.
    /// </summary>
    private bool IsOpenToRain(
        Entity<MapGridComponent> grid,
        Vector2i index,
        MapId mapId,
        Matrix3x2 gridWorld)
    {
        var key = (grid.Owner, index);
        if (_openCache.TryGetValue(key, out var cached))
            return cached;

        var open = false;
        if (_map.TryGetTileRef(grid, grid, index, out var tile) &&
            _weather.CanWeatherAffect(grid, grid, tile))
        {
            // Blockers live in world space, but tile indices are grid space: convert the tile center.
            var worldCenter = Vector2.Transform(new Vector2(index.X + 0.5f, index.Y + 0.5f), gridWorld);
            open = !IsRMCWeatherBlocked(mapId, worldCenter);
        }

        _openCache[key] = open;
        return open;
    }

    /// <summary>
    ///     Whether the tile holds an anchored FOV occluder (a wall).
    /// </summary>
    private bool IsWall(Entity<MapGridComponent> grid, Vector2i index)
    {
        foreach (var uid in _map.GetAnchoredEntities(grid.Owner, grid.Comp, index))
        {
            if (_entMan.TryGetComponent(uid, out OccluderComponent? occluder) && occluder.Enabled)
                return true;
        }

        return false;
    }

    private bool IsRMCWeatherBlocked(MapId mapId, Vector2 worldPosition)
    {
        // Client overlay uses the same sprite-bound blockers as server gameplay effects.
        _weatherBlockers.Clear();
        var radius = RMCWeatherConstants.BlockerLookupRadius;
        var bounds = new Box2(
            worldPosition - new Vector2(radius, radius),
            worldPosition + new Vector2(radius, radius));
        _lookup.GetEntitiesIntersecting(mapId, bounds, _weatherBlockers, LookupFlags.Static | LookupFlags.Approximate);

        foreach (var blocker in _weatherBlockers)
        {
            var uid = blocker.Owner;
            if (!_entMan.TryGetComponent(uid, out TransformComponent? xform))
                continue;

            var blockerBounds = _lookup.GetAABBNoContainer(uid,
                _xform.GetWorldPosition(xform),
                _xform.GetWorldRotation(xform));

            if (blockerBounds.Contains(worldPosition))
                return true;
        }

        return false;
    }

    public float GetWeatherAlpha(EntityUid mapUid)
    {
        if (!_entMan.TryGetComponent(mapUid, out WeatherComponent? weather))
            return 0f;

        var alpha = 0f;
        foreach (var data in weather.Weather.Values)
        {
            alpha = MathF.Max(alpha, _weather.GetPercent(data, mapUid));
        }

        return Math.Clamp(alpha, 0f, 1f);
    }

    protected override void DisposeBehavior()
    {
        base.DisposeBehavior();
        _mask?.Dispose();
        _mask = null;
        _maskBlurBuffer?.Dispose();
        _maskBlurBuffer = null;
        _densityCache.Clear();
        _openCache.Clear();
    }
}
