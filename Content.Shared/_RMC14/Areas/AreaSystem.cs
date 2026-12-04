using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Components;
using Content.Shared._RMC14.Dropship.Weapon;
using Content.Shared._RMC14.GameStates;
using Content.Shared._RMC14.Warps;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.GameTicking;
using Content.Shared.Maps;
using Content.Shared.Popups;
using Content.Shared.Tag;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.Areas;

public sealed class AreaSystem : EntitySystem
{
    [Dependency] private readonly IComponentFactory _compFactory = default!;
    [Dependency] private readonly IConfigurationManager _config = default!;
    [Dependency] private readonly SharedGameTicker _gameTicker = default!;
    [Dependency] private readonly SharedMapSystem _map = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly IPrototypeManager _prototypes = default!;
    [Dependency] private readonly SharedRMCPvsSystem _rmcPvs = default!;
    [Dependency] private readonly SharedRMCWarpSystem _rmcWarp = default!;
    [Dependency] private readonly TagSystem _tag = default!;
    [Dependency] private readonly ITileDefinitionManager _tile = default!;
    [Dependency] private readonly SharedTransformSystem _transform = default!;
    [Dependency] private readonly TurfSystem _turf = default!;
    [Dependency] private readonly EntityLookupSystem _lookup = default!;
    [Dependency] private readonly SharedDropshipWeaponSystem _weapon = default!;

    private static readonly ProtoId<TagPrototype> WallTag = "Wall";
    private static readonly Color DefaultMinimapColor = Color.FromHex("#6c6767d8");

    private EntityQuery<AreaComponent> _areaQuery;
    private EntityQuery<AreaGridComponent> _areaGridQuery;
    private EntityQuery<AreaLabelComponent> _areaLabelQuery;
    private EntityQuery<DamageableComponent> _damageableQuery;
    private EntityQuery<MapGridComponent> _mapGridQuery;
    private EntityQuery<MinimapColorComponent> _minimapColorQuery;
    private EntityQuery<XenoConstructComponent> _xenoConstruct;

    private readonly List<EntityUid> _toRender = new();
    private readonly HashSet<Entity<FlareSignalComponent>> _flareEnts = new();

    private TimeSpan _earlySpreadHiveTime;

    public override void Initialize()
    {
        _areaQuery = GetEntityQuery<AreaComponent>();
        _areaGridQuery = GetEntityQuery<AreaGridComponent>();
        _areaLabelQuery = GetEntityQuery<AreaLabelComponent>();
        _damageableQuery = GetEntityQuery<DamageableComponent>();
        _mapGridQuery = GetEntityQuery<MapGridComponent>();
        _minimapColorQuery = GetEntityQuery<MinimapColorComponent>();
        _xenoConstruct = GetEntityQuery<XenoConstructComponent>();

        SubscribeLocalEvent<AreaGridComponent, MapInitEvent>(OnAreaGridMapInit);
        SubscribeLocalEvent<RoofingEntityComponent, MapInitEvent>(OnRoofMapInit);
        SubscribeLocalEvent<RoofingEntityComponent, EntityTerminatingEvent>(OnRoofRemoved);

        Subs.CVar(_config, RMCCVars.RMCHiveSpreadEarlyMinutes, v => _earlySpreadHiveTime = TimeSpan.FromMinutes(v), true);
    }

    private void UpdateRoof(Entity<RoofingEntityComponent> ent)
    {
        _flareEnts.Clear();
        var roofCoords = _transform.GetMoverCoordinates(ent);
        _lookup.GetEntitiesInRange(roofCoords, ent.Comp.Range, _flareEnts);

        foreach (var foundEnt in _flareEnts)
        {
            if (HasComp<ActiveFlareSignalComponent>(foundEnt)) //This component indicates that the flare is arming, so we wait for that to update the visuals instead
                continue;
            _weapon.UpdateSignalFlareVisuals(foundEnt);
        }

        var ev = new RoofingEntityChangedEvent(ent);
        RaiseLocalEvent(ref ev);
    }

    private void OnRoofMapInit(Entity<RoofingEntityComponent> ent, ref MapInitEvent args)
    {
        UpdateRoof(ent);
    }

    private void OnRoofRemoved(Entity<RoofingEntityComponent> ent, ref EntityTerminatingEvent args)
    {
        ent.Comp.CanCAS = true;
        UpdateRoof(ent);
    }

    private void OnAreaGridMapInit(Entity<AreaGridComponent> ent, ref MapInitEvent args)
    {
        _toRender.Add(ent);

        var areas = ent.Comp.Areas.Values.DistinctBy(a => a.Id);
        foreach (var area in areas)
        {
            if (ent.Comp.AreaEntities.ContainsKey(area))
            {
                Log.Warning($"Duplicate area {area} found in entity {ToPrettyString(ent)}");
                continue;
            }

            EnsureAreaEntityExists(ent.Comp, area);
        }
    }

    private void EnsureAreaEntityExists(AreaGridComponent areaGrid, EntProtoId<AreaComponent> area)
    {
        if (!areaGrid.AreaEntities.ContainsKey(area))
        {
            var areaEnt = Spawn(area, MapCoordinates.Nullspace);
            areaGrid.AreaEntities[area] = areaEnt;
            _rmcPvs.AddGlobalOverride(areaEnt);
        }
    }

    public void ReplaceArea(AreaGridComponent areaGrid, Vector2i position, EntProtoId<AreaComponent> area)
    {
        areaGrid.Areas[position] = area;

        EnsureAreaEntityExists(areaGrid, area);
    }

    public bool TryGetAreaId(AreaGridComponent grid, Vector2i indices, out EntProtoId<AreaComponent> area)
    {
        return grid.Areas.TryGetValue(indices, out area);
    }

    public void RefreshMinimap(EntityUid grid)
    {
        if (!_toRender.Contains(grid))
            _toRender.Add(grid);
    }

    public bool SetAlwaysPowered(Entity<AreaComponent> area, bool alwaysPowered)
    {
        if (area.Comp.AlwaysPowered == alwaysPowered)
            return false;

        area.Comp.AlwaysPowered = alwaysPowered;
        Dirty(area);
        return true;
    }

    public bool TryGetArea(
        Entity<MapGridComponent, AreaGridComponent?> grid,
        Vector2i indices,
        [NotNullWhen(true)] out Entity<AreaComponent>? area,
        [NotNullWhen(true)] out EntityPrototype? areaPrototype)
    {
        area = default;
        areaPrototype = default;
        if (!Resolve(grid, ref grid.Comp2, false))
            return false;

        if (!grid.Comp2.Areas.TryGetValue(indices, out var areaProtoId))
            return false;

        if (!_prototypes.TryIndex(areaProtoId, out areaPrototype))
            return false;

        if (!grid.Comp2.AreaEntities.TryGetValue(areaProtoId, out var areaEnt) ||
            !TryComp(areaEnt, out AreaComponent? areaComp))
        {
            return false;
        }

        area = (areaEnt, areaComp);
        return true;
    }

    public bool TryGetArea(
        EntityCoordinates coordinates,
        [NotNullWhen(true)] out Entity<AreaComponent>? area,
        [NotNullWhen(true)] out EntityPrototype? areaPrototype)
    {
        area = default;
        areaPrototype = default;
        if (_transform.GetGrid(coordinates) is not { } gridId ||
            !_mapGridQuery.TryComp(gridId, out var grid) ||
            !_areaGridQuery.TryComp(gridId, out var areaGrid))
        {
            return false;
        }

        var indices = _map.CoordinatesToTile(gridId, grid, coordinates);
        return TryGetArea((gridId, grid, areaGrid), indices, out area, out areaPrototype);
    }

    public bool TryGetArea(
        MapCoordinates coordinates,
        [NotNullWhen(true)] out Entity<AreaComponent>? area,
        [NotNullWhen(true)] out EntityPrototype? areaPrototype)
    {
        return TryGetArea(_transform.ToCoordinates(coordinates), out area, out areaPrototype);
    }

    public bool TryGetArea(
        EntityUid coordinates,
        [NotNullWhen(true)] out Entity<AreaComponent>? area,
        [NotNullWhen(true)] out EntityPrototype? areaPrototype)
    {
        return TryGetArea(coordinates.ToCoordinates(), out area, out areaPrototype);
    }

    public bool TryGetAllAreas(EntityCoordinates coordinates, [NotNullWhen(true)] out Entity<AreaGridComponent>? areaGrid)
    {
        areaGrid = null;
        if (_transform.GetMap(coordinates) is not { } mapId ||
            !_areaGridQuery.TryComp(mapId, out var areaGridComp))
        {
            return false;
        }

        areaGrid = (mapId, areaGridComp);
        return true;
    }

    public bool BioscanBlocked(EntityUid coordinates, out string? name)
    {
        name = default;
        if (!TryGetArea(coordinates, out var area, out var areaProto))
            return false;

        name = areaProto.Name;
        return area.Value.Comp.AvoidBioscan;
    }

    public bool IsWeatherEnabled(Entity<MapGridComponent> grid, Vector2i indices)
    {
        if (!TryGetArea(grid, indices, out var area, out _))
            return false;

        if (IsRoofed(new EntityCoordinates(grid.Owner, indices), r => !r.Comp.CanMortarPlace))
            return false;

        return area.Value.Comp.WeatherEnabled;
    }

    public bool IsLightBlocked(Entity<MapGridComponent> grid, Vector2i indices)
    {
        if (!TryGetArea(grid, indices, out var area, out _))
            return false;

        if (IsRoofed(new EntityCoordinates(grid.Owner, indices), r => !r.Comp.CanMortarPlace))
            return true;

        return !area.Value.Comp.WeatherEnabled;
    }

    public bool CanCAS(EntityCoordinates coordinates)
    {
        if (!TryGetArea(coordinates, out var area, out _))
            return false;

        if (IsRoofed(coordinates, r => !r.Comp.CanCAS))
            return false;

        return area.Value.Comp.CAS;
    }

    public bool CanMortarFire(EntityCoordinates coordinates)
    {
        if (!TryGetArea(coordinates, out var area, out _))
            return false;

        if (IsRoofed(coordinates, r => !r.Comp.CanMortarFire))
            return false;

        return area.Value.Comp.MortarFire;
    }

    public bool CanMortarPlacement(EntityCoordinates coordinates)
    {
        if (!TryGetArea(coordinates, out var area, out _))
            return false;

        if (IsRoofed(coordinates, r => !r.Comp.CanMortarPlace))
            return false;

        return area.Value.Comp.MortarPlacement;
    }

    public bool CanOrbitalBombard(EntityCoordinates coordinates, out bool roofed)
    {
        roofed = false;
        if (!TryGetArea(coordinates, out var area, out _))
            return false;

        if (IsRoofed(coordinates, r => !r.Comp.CanOrbitalBombard))
        {
            roofed = true;
            return false;
        }

        return area.Value.Comp.OB;
    }

    public bool CanFulton(EntityCoordinates coordinates)
    {
        if (!TryGetArea(coordinates, out var area, out _))
            return false;

        if (IsRoofed(coordinates, r => !r.Comp.CanFulton))
            return false;

        return area.Value.Comp.Fulton;
    }

    public bool CanLase(EntityCoordinates coordinates)
    {
        if (!TryGetArea(coordinates, out var area, out _))
            return false;

        if (IsRoofed(coordinates, r => !r.Comp.CanLase))
            return false;

        return area.Value.Comp.Lasing;
    }

    public bool CanMedevac(EntityCoordinates coordinates)
    {
        if (!TryGetArea(coordinates, out var area, out _))
            return false;

        if (IsRoofed(coordinates, r => !r.Comp.CanMedevac))
            return false;

        return area.Value.Comp.Medevac;
    }

    public bool CanParadrop(EntityCoordinates coordinates)
    {
        if (!TryGetArea(coordinates, out var area, out _))
            return false;

        if (IsRoofed(coordinates, r => !r.Comp.CanParadrop))
            return false;

        return area.Value.Comp.Paradropping;
    }

    private bool IsRoofed(EntityCoordinates coordinates, Predicate<Entity<RoofingEntityComponent>> predicate)
    {
        var roofs = EntityQueryEnumerator<RoofingEntityComponent>();
        while (roofs.MoveNext(out var uid, out var roof))
        {
            if (!predicate((uid, roof)))
                continue;

            if (coordinates.TryDistance(EntityManager, uid.ToCoordinates(), out var distance) &&
                distance <= roof.Range)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsRoofed(MapCoordinates mapCoordinates, Predicate<Entity<RoofingEntityComponent>> predicate)
    {
        var roofs = EntityQueryEnumerator<RoofingEntityComponent>();
        while (roofs.MoveNext(out var uid, out var roof))
        {
            if (!predicate((uid, roof)))
                continue;

            var distance = (mapCoordinates.Position - _transform.ToMapCoordinates(uid.ToCoordinates()).Position).Length();

            if (distance <= roof.Range)
            {
                return true;
            }
        }

        return false;
    }

    public bool CanResinPopup(Entity<MapGridComponent, AreaGridComponent?> grid, Vector2i indices, EntityUid? user, bool popup = true)
    {
        if (!TryGetArea(grid, indices, out var area, out _))
            return true;

        if (area.Value.Comp.WeedKilling)
        {
            if (user != null && popup)
                _popup.PopupClient("This area is unsuited to host the hive!", user.Value, user.Value, PopupType.MediumCaution);

            return false;
        }

        if (area.Value.Comp.ResinAllowed)
            return true;

        var roundDuration = _gameTicker.RoundDuration();
        if (roundDuration > _earlySpreadHiveTime)
            return true;

        if (user != null && popup)
            _popup.PopupClient("It's too early to spread the hive this far.", user.Value, user.Value, PopupType.MediumCaution);

        return false;
    }

    public bool CanXenoHiveSetupPopup(Entity<MapGridComponent, AreaGridComponent?> grid, Vector2i indices, EntityUid? user, bool popup = true)
    {
        if (!TryGetArea(grid, indices, out var area, out _))
            return true;

        if (!IsXenoHiveSetupRestricted(area.Value, _gameTicker.RoundDuration(), out var remaining))
            return true;

        if (user != null && popup)
            PopupXenoHiveSetupRestricted(user.Value, remaining);

        return false;
    }

    public bool CanXenoHiveSetupPopup(EntityCoordinates coordinates, EntityUid? user, bool popup = true)
    {
        if (!TryGetArea(coordinates, out var area, out _))
            return true;

        if (!IsXenoHiveSetupRestricted(area.Value, _gameTicker.RoundDuration(), out var remaining))
            return true;

        if (user != null && popup)
            PopupXenoHiveSetupRestricted(user.Value, remaining);

        return false;
    }

    public bool CanXenoHiveSetupPopup(EntityUid coordinates, EntityUid? user, bool popup = true)
    {
        return CanXenoHiveSetupPopup(coordinates.ToCoordinates(), user, popup);
    }

    public bool IsXenoHiveSetupRestricted(EntityCoordinates coordinates, out TimeSpan remaining)
    {
        remaining = TimeSpan.Zero;
        return TryGetArea(coordinates, out var area, out _) &&
               IsXenoHiveSetupRestricted(area.Value, _gameTicker.RoundDuration(), out remaining);
    }

    private void PopupXenoHiveSetupRestricted(EntityUid user, TimeSpan remaining)
    {
        var message = remaining > TimeSpan.Zero
            ? Loc.GetString("rmc-xeno-hive-setup-area-restricted-remaining", ("time", FormatXenoHiveSetupRestrictionTime(remaining)))
            : Loc.GetString("rmc-xeno-hive-setup-area-restricted");

        _popup.PopupClient(message, user, user, PopupType.MediumCaution);
    }

    private static string FormatXenoHiveSetupRestrictionTime(TimeSpan remaining)
    {
        if (remaining.TotalHours >= 1)
            return $"{(int) remaining.TotalHours}:{remaining.Minutes:D2}:{remaining.Seconds:D2}";

        return remaining.ToString(@"mm\:ss");
    }

    public bool IsXenoHiveSetupRestricted(Entity<AreaComponent> area, TimeSpan roundDuration, out TimeSpan remaining)
    {
        remaining = TimeSpan.Zero;
        if (area.Comp.XenoHiveSetupRestriction is not { } restriction)
            return false;

        remaining = restriction - roundDuration;
        if (remaining <= TimeSpan.Zero)
        {
            remaining = TimeSpan.Zero;
            return false;
        }

        return true;
    }

    public void SetXenoHiveSetupRestriction(Entity<AreaComponent> area, TimeSpan? restriction)
    {
        if (area.Comp.XenoHiveSetupRestriction == restriction)
            return;

        area.Comp.XenoHiveSetupRestriction = restriction;
        Dirty(area);
    }

    public bool CanSupplyDrop(MapCoordinates mapCoordinates)
    {
        if (!TryGetArea(mapCoordinates, out var area, out _))
            return false;

        if (IsRoofed(mapCoordinates, r => !r.Comp.CanSupplyDrop))
            return false;

        return area.Value.Comp.SupplyDrop;
    }

    public void TrySetCanOrbitalBombardRoofing(Entity<RoofingEntityComponent?> roofing, bool ob)
    {
        if (!Resolve(roofing, ref roofing.Comp, false) ||
            roofing.Comp.CanOrbitalBombard == ob)
        {
            return;
        }

        roofing.Comp.CanOrbitalBombard = ob;
        Dirty(roofing);

        var ev = new RoofingEntityChangedEvent(roofing);
        RaiseLocalEvent(ref ev);
    }

    public string GetAreaName(EntityUid coordinates)
    {
        return TryGetArea(coordinates.ToCoordinates(), out _, out var area)
            ? area.Name
            : Loc.GetString("rmc-tacmap-alert-no-area");
    }

    public override void Update(float frameTime)
    {
        try
        {
            foreach (var ent in _toRender)
            {
                if (!TryComp(ent, out AreaGridComponent? areaGrid) ||
                    !TryComp(ent, out MapGridComponent? mapGrid))
                {
                    continue;
                }

                areaGrid.Colors.Clear();
                areaGrid.Labels.Clear();
                Dirty(ent, areaGrid);

                var tiles = _map.GetAllTilesEnumerator(ent, mapGrid);
                var areasOccupied = new Dictionary<EntProtoId<AreaComponent>, (int Resin, int Buildable)>();
                while (tiles.MoveNext(out var tileRefNullable))
                {
                    var tileRef = tileRefNullable.Value;
                    var pos = tileRef.GridIndices;
                    var anchoredEnumerator = _map.GetAnchoredEntitiesEnumerator(ent, mapGrid, pos);

                    var found = false;
                    var invincibleWall = false;
                    var xenoConstruct = false;
                    while (anchoredEnumerator.MoveNext(out var anchored))
                    {
                        if (_minimapColorQuery.TryComp(anchored, out var minimapColor))
                        {
                            areaGrid.Colors[pos] = minimapColor.Color;
                            found = true;
                        }

                        if (_areaLabelQuery.HasComp(anchored))
                            areaGrid.Labels[pos] = _rmcWarp.GetName(anchored.Value) ?? Name(anchored.Value);

                        if (!invincibleWall && _tag.HasTag(anchored.Value, WallTag) && !_damageableQuery.HasComp(anchored.Value))
                            invincibleWall = true;

                        if (_xenoConstruct.HasComp(anchored))
                            xenoConstruct = true;
                    }

                    areaGrid.Areas.TryGetValue(pos, out var area);
                    (int Resin, int Buildable)? areaOccupied = null;
                    if (xenoConstruct)
                    {
                        areaOccupied ??= areasOccupied.GetOrNew(area);
                        areaOccupied = (areaOccupied.Value.Resin + 1, areaOccupied.Value.Buildable);
                    }

                    if (!invincibleWall)
                    {
                        areaOccupied ??= areasOccupied.GetOrNew(area);
                        areaOccupied = (areaOccupied.Value.Resin, areaOccupied.Value.Buildable + 1);
                    }

                    if (areaOccupied != null)
                        areasOccupied[area] = areaOccupied.Value;

                    if (found)
                        continue;

                    var tile = _turf.GetContentTileDefinition(tileRef);
                    var color = tile.MinimapColor != default ? tile.MinimapColor : DefaultMinimapColor;
                    if (areaGrid.Areas.TryGetValue(pos, out area) &&
                        area.TryGet(out var areaComp, _prototypes, _compFactory) &&
                        areaComp.MinimapColor != default)
                    {
                        color = Color.InterpolateBetween(color, areaComp.MinimapColor, 0.5f);
                    }

                    areaGrid.Colors[pos] = color;
                }

                foreach (var (areaProto, (resin, buildable)) in areasOccupied)
                {
                    if (!areaGrid.AreaEntities.TryGetValue(areaProto, out var area) ||
                        !_areaQuery.TryComp(area, out var areaComp))
                    {
                        continue;
                    }

                    areaComp.ResinConstructCount = resin;
                    areaComp.BuildableTiles = buildable;
                    Dirty(area, areaComp);
                }

                Dirty(ent, areaGrid);

                var renderedEv = new AreaGridRenderedEvent();
                RaiseLocalEvent(ent, ref renderedEv);
            }
        }
        finally
        {
            _toRender.Clear();
        }
    }
}
