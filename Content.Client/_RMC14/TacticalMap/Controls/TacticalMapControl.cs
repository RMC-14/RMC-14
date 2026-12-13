using System.Linq;
using System.Numerics;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.TacticalMap;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._RMC14.TacticalMap.Controls;

public enum TacticalMapLabelMode
{
    All = 0,
    Tactical = 1,
    Area = 2,
}

[Flags]
public enum TacticalMapOverlays
{
    None = 0,
    Roof0 = 1 << 0,
    Roof1 = 1 << 1,
    Roof2 = 1 << 2,
    Roof3 = 1 << 3,
    Roof4 = 1 << 4,
    LinkedLz = 1 << 5,
}

public sealed partial class TacticalMapControl : Control
{
    public const float OverlayUnitsPerTile = 3f;
    public const float MinDragDistance = 10f;

    private const float BaseBlipSize = 14f;
    private const float ClickTolerance = 8f;
    private const float MapTileOpacity = 0.75f;

    private static readonly ProtoId<ShaderPrototype> CoordinateGridShader = "RMCTacMapCoordinateGrid";
    private static readonly ProtoId<ShaderPrototype> GridShader = "RMCTacMapGrid";
    private static readonly ProtoId<ShaderPrototype> CrtShader = "RMCTacMapCrt";

    private static readonly ResPath RotStageRsi = new("/Textures/_RMC14/Interface/map_blips/Other/rot_stage.rsi");
    public static readonly SpriteSpecifier.Rsi BackgroundRsi = new(new ResPath("/Textures/_RMC14/Interface/map_blips/UNMC/backgrounds.rsi"), "background");
    private static readonly SpriteSpecifier.Rsi DefibbableRsi = new(RotStageRsi, "defibbable");
    private static readonly SpriteSpecifier.Rsi Defibbable2Rsi = new(RotStageRsi, "defibbable2");
    private static readonly SpriteSpecifier.Rsi Defibbable3Rsi = new(RotStageRsi, "defibbable3");
    private static readonly SpriteSpecifier.Rsi Defibbable4Rsi = new(RotStageRsi, "defibbable4");
    private static readonly SpriteSpecifier.Rsi UndefibbableRsi = new(RotStageRsi, "undefibbable");
    private static readonly SpriteSpecifier.Rsi MissingIconRsi = new(new ResPath("/Textures/_RMC14/Interface/map_blips/Other/other.rsi"), "unknown");
    private static readonly SpriteSpecifier.Rsi HiveLeaderRsi = new(new ResPath("/Textures/_RMC14/Interface/map_blips/Xeno/castes.rsi"), "xenoleader");
    private static readonly SpriteSpecifier.Rsi MortarRsi = new(new ResPath("/Textures/_RMC14/Interface/map_blips/UNMC/marine.rsi"), "mortar");
    private static readonly ResPath CrtOverlayPath = new("/Textures/_RMC14/Interface/TacticalMap/crt_overlay.png");
    private static readonly Color OrbitalBombardCoverColor = Color.FromHex("#9B59B6");
    private static readonly Color CasCoverColor = Color.FromHex("#4FD2A3");

    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IResourceCache _resourceCache = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly SpriteSystem _sprite;
    private readonly AreaSystem _area;
    private readonly TacticalMapSystem _tacticalMapSystem;
    private readonly ShaderInstance _coordinateGridShader;
    private readonly ShaderInstance _gridShader;
    private readonly ShaderInstance _crtShader;
    private readonly ShaderInstance _crtGlowShader;
    private readonly Texture? _crtOverlayTexture;

    private readonly Dictionary<SpriteSpecifier.Rsi, SpriteSpecifier.Rsi> _icons = new();
    private readonly List<TacticalMapBlipView> _blips = new();
    private readonly List<int> _structureBlips = new();
    private readonly List<(Vector2i Tile, Color Color)> _structureTiles = new();
    private readonly Dictionary<Vector2i, TacticalMapTileFlags> _structureBlocked = new();
    private List<(Vector2i Indices, TacticalMapTileFlags Blocked, float Range)> _roofs = new();
    private List<(Vector2i Indices, TacticalMapTileFlags Blocked, float Range)> _roofsBuffer = new();
    private readonly List<TacticalMapCanvasLayer> _layers = new();
    private IReadOnlyList<TacticalMapTrail> _trails = Array.Empty<TacticalMapTrail>();
    private float _trailsFrom;
    private float _trailsTo;
    private NetEntity? _selfEntity;
    private Vector2i? _selfIndices;
    private TacticalMapBlip? _selfBlip;
    private Vector2i? _watchedIndices;
    private Vector2i? _routeFrom;
    private Vector2i? _routeTo;
    private Color _routeColor = Color.White;

    private Vector2i? _mortarCenter;
    private int _mortarMinRange;
    private int _mortarMaxRange;
    private readonly List<Vector2i> _mortarTiles = new();

    private TacticalMapTool? _tool;

    public readonly List<TacticalMapStroke> OverlayStrokes = new();

    public TacticalMapCanvasDraft? Draft { get; private set; }

    public float BlipSizeMultiplier { get; set; } = 0.9f;
    public float BlipAlpha { get; set; } = 1f;
    public bool LabelsEnabled { get; set; } = true;
    public TacticalMapLabelMode LabelMode { get; set; } = TacticalMapLabelMode.All;
    public TacticalMapOverlays Overlays { get; set; }
    public bool PointMode { get; set; }
    public NetEntity? HighlightedTrail { get; set; }
    public bool CrtOverlay { get; set; } = true;
    public TacticalMapTheme MapTheme { get; set; } = TacticalMapTheme.Marine;
    public bool AllowBlipClicks { get; set; } = true;
    public bool RemovableBlipClicks { get; set; }
    public Color DrawColor { get; set; } = Color.Black;
    public float DrawThickness { get; set; } = 2f;
    public int LineLimit { get; set; } = 4000;
    public int LabelMaxLength { get; set; } = 64;

    public event Action<NetEntity>? BlipClicked;
    public event Action<NetEntity, Vector2i>? BlipRightClicked;
    public event Action<Vector2i>? PointClicked;
    public event Action<Vector2i, Vector2>? ContextMenuRequested;
    public event Action<Vector2i?>? HoverChanged;
    public event Action? DraftChanged;
    public event Action? UserInteraction;
    public event Action? Panned;

    public TacticalMapControl()
    {
        IoCManager.InjectDependencies(this);
        _sprite = _entMan.System<SpriteSystem>();
        _area = _entMan.System<AreaSystem>();
        _tacticalMapSystem = _entMan.System<TacticalMapSystem>();
        _coordinateGridShader = _prototypes.Index(CoordinateGridShader).InstanceUnique();
        _gridShader = _prototypes.Index(GridShader).InstanceUnique();
        _crtShader = _prototypes.Index(CrtShader).InstanceUnique();
        _crtGlowShader = _prototypes.Index(CrtShader).InstanceUnique();
        if (_resourceCache.TryGetResource<TextureResource>(CrtOverlayPath, out var crtOverlay))
            _crtOverlayTexture = crtOverlay.Texture;
        MouseFilter = MouseFilterMode.Stop;
        RectClipContent = true;
    }

    public TacticalMapTool? Tool
    {
        get => _tool;
        set
        {
            if (_tool == value)
                return;

            _toolActive = false;
            _tool?.Cancel();
            _tool = value;
        }
    }

    // unsent edits stay on screen after leaving draw mode
    public bool IsDraftVisible => Draft != null && (_tool != null || Draft.Dirty);

    public void SetDraft(TacticalMapCanvasDraft? draft)
    {
        if (Draft == draft)
            return;

        _toolActive = false;
        _tool?.Cancel();
        var wasEnabled = GetCoordinateGrid().Enabled;
        Draft = draft;
        if (wasEnabled != GetCoordinateGrid().Enabled)
            ClampView();
    }

    public void NotifyDraftChanged()
    {
        DraftChanged?.Invoke();
    }

    public void SetBlips(IReadOnlyList<TacticalMapBlipView> blips)
    {
        _blips.Clear();
        _blips.AddRange(blips);
        _structureBlips.Clear();
        _roofsBuffer.Clear();
        for (var i = 0; i < _blips.Count; i++)
        {
            var blip = _blips[i].Blip;
            if (!IsStructureBlip(blip))
                continue;

            _structureBlips.Add(i);
            _roofsBuffer.Add((blip.Indices, blip.RoofBlocked, blip.RoofRange));
        }

        if (_roofsBuffer.SequenceEqual(_roofs))
            return;

        (_roofs, _roofsBuffer) = (_roofsBuffer, _roofs);
        RebuildStructureOverlays();
        RebuildMortarTiles();
    }

    public void SetSelf(NetEntity? entity, Vector2i? indices, TacticalMapBlip? blip = null)
    {
        _selfEntity = entity;
        _selfIndices = indices;
        _selfBlip = blip;
        if (entity == null || blip != null)
            return;

        foreach (var view in _blips)
        {
            if (view.Entity != entity)
                continue;

            _selfBlip = view.Blip;
            break;
        }
    }

    public Vector2i? SelfIndices => _selfIndices;

    public void SetRoute(Vector2i? from, Vector2i? to, Color color)
    {
        _routeFrom = from;
        _routeTo = to;
        _routeColor = color;
    }

    public void SetWatched(Vector2i? indices)
    {
        _watchedIndices = indices;
    }

    public void SetLayers(IReadOnlyList<TacticalMapCanvasLayer> layers)
    {
        var wasEnabled = GetCoordinateGrid().Enabled;
        _layers.Clear();
        _layers.AddRange(layers);
        _publishedCoordinateGrid = TacticalMapCoordinateGrid.Default;
        foreach (var layer in _layers)
        {
            if (!layer.CoordinateGrid.Enabled)
                continue;

            _publishedCoordinateGrid = layer.CoordinateGrid;
            break;
        }

        if (wasEnabled != GetCoordinateGrid().Enabled)
            ClampView();
    }

    public void SetTrails(IReadOnlyList<TacticalMapTrail> trails, float from, float to)
    {
        _trails = trails;
        _trailsFrom = from;
        _trailsTo = to;
    }

    public void SetMortarMarker(Vector2i center, int minRange, int maxRange)
    {
        _mortarCenter = center;
        _mortarMinRange = Math.Max(0, minRange);
        _mortarMaxRange = Math.Max(_mortarMinRange, maxRange);
        RebuildMortarTiles();
    }

    public void ClearMortarMarker()
    {
        _mortarCenter = null;
        _mortarTiles.Clear();
    }

    public bool HasMortarMarker => _mortarCenter != null;

    private void RebuildMortarTiles()
    {
        _mortarTiles.Clear();
        if (_mortarCenter is not { } center || _mortarMaxRange <= 0)
            return;

        var maxSquared = _mortarMaxRange * _mortarMaxRange;
        var minSquared = _mortarMinRange * _mortarMinRange;
        for (var dx = -_mortarMaxRange; dx <= _mortarMaxRange; dx++)
        {
            for (var dy = -_mortarMaxRange; dy <= _mortarMaxRange; dy++)
            {
                var distance = dx * dx + dy * dy;
                if (distance > maxSquared || distance < minSquared)
                    continue;

                var tile = new Vector2i(center.X + dx, center.Y + dy);
                if (TryGetTileFlags(tile, out var packed) &&
                    (GetEffectiveFlags(tile, packed) & TacticalMapTileFlags.MortarFire) != 0)
                {
                    _mortarTiles.Add(tile);
                }
            }
        }
    }

    // only from structure blips this viewer can see
    private TacticalMapTileFlags GetEffectiveFlags(Vector2i tile, uint packed)
    {
        return TacticalMapChunk.GetAreaFlags(packed) & ~_structureBlocked.GetValueOrDefault(tile);
    }

    // shades what roofing structures protect from ob & cas, only on tiles where the area would allow it
    private void RebuildStructureOverlays()
    {
        _structureTiles.Clear();
        _structureBlocked.Clear();
        foreach (var (indices, blocked, range) in _roofs)
        {
            var max = (int) MathF.Ceiling(range);
            var rangeSquared = range * range;
            for (var dx = -max; dx <= max; dx++)
            {
                for (var dy = -max; dy <= max; dy++)
                {
                    if (dx * dx + dy * dy > rangeSquared)
                        continue;

                    var tile = new Vector2i(indices.X + dx, indices.Y + dy);
                    _structureBlocked[tile] = _structureBlocked.GetValueOrDefault(tile) | blocked;
                }
            }
        }

        foreach (var (tile, blocked) in _structureBlocked)
        {
            if (!TryGetTileFlags(tile, out var packed))
                continue;

            var covered = TacticalMapChunk.GetAreaFlags(packed) & blocked;
            if ((covered & TacticalMapTileFlags.OrbitalBombard) != 0)
                _structureTiles.Add((tile, OrbitalBombardCoverColor));
            else if ((covered & TacticalMapTileFlags.CAS) != 0)
                _structureTiles.Add((tile, CasCoverColor));
        }
    }

    private static bool IsStructureBlip(TacticalMapBlip blip)
    {
        return blip.RoofBlocked != TacticalMapTileFlags.None && blip.RoofRange > 0f;
    }

    private bool TryFindHoveredBlip(Vector2 pixel, out TacticalMapBlip found)
    {
        found = default;
        if (!_hasBase)
            return false;

        var half = GetBlipSize() / 2f;

        // self is drawn from the user component, so check it first & skip its feed copy
        if (_selfIndices is { } selfIndices && _selfBlip is { } selfBlip && IsOver(pixel, selfIndices, half))
        {
            found = selfBlip with { Indices = selfIndices };
            return true;
        }

        for (var i = _blips.Count - 1; i >= 0; i--)
        {
            var view = _blips[i];
            if (_selfIndices != null && view.Entity == _selfEntity)
                continue;

            if (!IsOver(pixel, view.Blip.Indices, half))
                continue;

            found = view.Blip;
            return true;
        }

        return false;
    }

    private bool IsOver(Vector2 pixel, Vector2i indices, float half)
    {
        var center = IndicesToPixelCenter(indices);
        return MathF.Abs(pixel.X - center.X) <= half && MathF.Abs(pixel.Y - center.Y) <= half;
    }

    // prefers a blip under the cursor, otherwise the closest one within click tolerance
    public bool TryFindBlip(Vector2 pixel, out TacticalMapBlipView found)
    {
        found = default;
        if (!_hasBase)
            return false;

        var half = GetBlipSize() / 2f;
        var tolerance = ClickTolerance * GetOverlayScale();
        var exactIndex = -1;
        var exactDistance = float.MaxValue;
        var fallbackIndex = -1;
        var fallbackDistance = float.MaxValue;
        for (var i = _blips.Count - 1; i >= 0; i--)
        {
            var blip = _blips[i];
            var center = TileToPixel(new Vector2(blip.Blip.Indices.X + 0.5f, blip.Blip.Indices.Y + 0.5f));
            var dx = MathF.Abs(pixel.X - center.X);
            var dy = MathF.Abs(pixel.Y - center.Y);
            var distance = dx * dx + dy * dy;
            if (dx <= half && dy <= half)
            {
                if (distance < exactDistance)
                {
                    exactIndex = i;
                    exactDistance = distance;
                }

                continue;
            }

            if (dx > half + tolerance || dy > half + tolerance || distance >= fallbackDistance)
                continue;

            fallbackIndex = i;
            fallbackDistance = distance;
        }

        var index = exactIndex >= 0 ? exactIndex : fallbackIndex;
        if (index < 0)
            return false;

        found = _blips[index];
        return true;
    }

    public TacticalMapAreaInfo GetAreaInfo(Vector2i indices)
    {
        var name = Loc.GetString("rmc-tacmap-alert-no-area");
        string? areaId = null;
        string? linkedLz = null;
        if (_map is { } map &&
            _entMan.TryGetComponent(map, out AreaGridComponent? areaGrid) &&
            _area.TryGetAreaId(areaGrid, indices, out var area))
        {
            areaId = area.Id;
            if (_prototypes.TryIndex<EntityPrototype>(area.Id, out var proto))
                name = proto.Name;

            linkedLz = _areaLinkedLz.GetValueOrDefault(area.Id);
        }

        TryGetTileFlags(indices, out var packed);
        return new TacticalMapAreaInfo(
            indices,
            name,
            areaId,
            _areaLabels.GetValueOrDefault(indices),
            FindTacticalLabel(indices)?.Text,
            TacticalMapChunk.GetAreaFlags(packed),
            _structureBlocked.GetValueOrDefault(indices),
            linkedLz);
    }

    private TacticalMapLabelData? FindTacticalLabel(Vector2i indices)
    {
        if (IsDraftVisible && Draft!.Labels.TryGetValue(indices, out var draftLabel))
            return draftLabel;

        for (var i = _layers.Count - 1; i >= 0; i--)
        {
            var layer = _layers[i];

            // the draft replaces the layer its editing
            if (IsDraftVisible && layer.Channel == Draft!.Channel)
                continue;

            if (layer.Labels.TryGetValue(indices, out var label))
                return label;
        }

        return null;
    }

    private Texture GetFrame(SpriteSpecifier.Rsi rsi, TimeSpan time)
    {
        if (!_icons.TryGetValue(rsi, out var icon))
        {
            icon = ResolveIcon(rsi);
            _icons[rsi] = icon;
        }

        return _sprite.GetFrame(icon, time);
    }

    private SpriteSpecifier.Rsi ResolveIcon(SpriteSpecifier.Rsi rsi)
    {
        var icon = new SpriteSpecifier.Rsi(SpriteSpecifierSerializer.TextureRoot / rsi.RsiPath, rsi.RsiState);
        if (_resourceCache.TryGetResource<RSIResource>(icon.RsiPath, out var resource) &&
            resource.RSI.TryGetState(icon.RsiState, out _))
        {
            return icon;
        }

        return MissingIconRsi;
    }
}
