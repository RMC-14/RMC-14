using System.Numerics;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.Light;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Acid;
using Content.Shared._RMC14.Xenonids.Announce;
using Content.Shared.Ghost;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Weather;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Weather;

public sealed partial class RMCWeatherSystem : EntitySystem
{
    private static readonly TimeSpan DefaultMinTimeBetweenChecks = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan DefaultMinCheckVariance = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan WeatherEffectInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WeatherCleanInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan WeatherEffectMessageMinDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan WeatherEffectMessageMaxDelay = TimeSpan.FromSeconds(120);
    private const float WeatherSirenPopupRange = 7f;

    private static readonly SoundSpecifier MarineWeatherWarningSound =
        new SoundPathSpecifier("/Audio/_RMC14/Effects/radiostatic.ogg", AudioParams.Default.WithVolume(-4));

    private static readonly SoundSpecifier XenoWeatherWarningSound =
        new SoundPathSpecifier("/Audio/_RMC14/Xeno/alien_distantroar_3.ogg", AudioParams.Default.WithVolume(-4));

    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private AreaSystem _area = default!;
    [Dependency] private SharedWeatherSystem _weather = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private RMCAmbientLightSystem _rmcLight = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedXenoAcidSystem _acid = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedMarineAnnounceSystem _marineAnnounce = default!;
    [Dependency] private SharedXenoAnnounceSystem _xenoAnnounce = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    private EntityQuery<BlockWeatherComponent> _blockQuery;
    // RMC weather blockers can protect only part of a tile, so cache the lookup set for point-in-bounds checks.
    private readonly HashSet<Entity<RMCBlockWeatherComponent>> _weatherBlockers = new();
    private List<Entity<MapGridComponent>> _gridResults = new();
    private Dictionary<EntityUid, Matrix3x2> _gridInverseMatricies = new();

    private const float WeatherOcclusionCacheCellSize = 0.5f;
    private readonly Dictionary<WeatherOcclusionKey, bool> _weatherOcclusionCache = new();
    private GameTick _lastCacheClearTick = GameTick.First;

    public override void Initialize()
    {
        base.Initialize();
        _blockQuery = GetEntityQuery<BlockWeatherComponent>();

        SubscribeLocalEvent<RMCWeatherCycleComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<RMCWeatherCycleComponent, ComponentShutdown>(OnCycleShutdown);
        SubscribeLocalEvent<DropshipLandedOnPlanetEvent>(OnDropshipLandedOnPlanet);
    }

    private void OnMapInit(Entity<RMCWeatherCycleComponent> ent, ref MapInitEvent args)
    {
        if (ent.Comp.WeatherEvents.Count <= 0)
            return;

        EnsureComp<RMCAmbientLightComponent>(ent);
        EnsureComp<RMCAmbientLightEffectsComponent>(ent);

        ent.Comp.State = RMCWeatherCycleState.Idle;
        ent.Comp.CurrentScreenOverlay = RMCWeatherScreenOverlay.None;
        ent.Comp.CurrentEventIndex = null;
        ent.Comp.ForcedEvent = null;
        ent.Comp.AdminForcedEvent = false;
        ent.Comp.CheckCooldown = ent.Comp.MinTimeBetweenEvents > TimeSpan.Zero
            ? _random.Next(ent.Comp.MinTimeBetweenEvents)
            : TimeSpan.Zero;
        ent.Comp.WarningRemaining = TimeSpan.Zero;
        ent.Comp.EventRemaining = TimeSpan.Zero;
        ent.Comp.LightningCooldown = TimeSpan.Zero;
        ent.Comp.EffectCooldown = WeatherEffectInterval;
        ent.Comp.CleanCooldown = WeatherCleanInterval;
        ent.Comp.FirstDropComplete = false;
        ent.Comp.EventStartedAt = TimeSpan.Zero;
        ent.Comp.CurrentDisplayData = null;
        Dirty(ent);
    }

    private void OnDropshipLandedOnPlanet(ref DropshipLandedOnPlanetEvent ev)
    {
        if (_net.IsClient)
            return;

        var mapId = Transform(ev.Dropship.Owner).MapID;
        var weatherQuery = EntityQueryEnumerator<RMCWeatherCycleComponent>();
        while (weatherQuery.MoveNext(out var uid, out var cycle))
        {
            if (Transform(uid).MapID != mapId || cycle.FirstDropComplete)
                continue;

            cycle.FirstDropComplete = true;
            Dirty(uid, cycle);
        }
    }

    public bool TryStartWeatherEvent(MapId mapId, string eventKey, bool skipWarning, bool adminForced, out string message)
    {
        if (!TryGetWeatherCycle(mapId, out var ent))
        {
            message = Loc.GetString("rmc-weather-command-no-cycle", ("map", mapId));
            return false;
        }

        if (ent.Comp.State is RMCWeatherCycleState.Warning or RMCWeatherCycleState.Running)
        {
            message = Loc.GetString("rmc-weather-command-already-active",
                ("state", ent.Comp.State),
                ("map", mapId));
            return false;
        }

        if (!TryGetWeatherEvent(ent.Comp, eventKey, out var weatherEvent, out message))
            return false;

        StartWarning(ent, weatherEvent, skipWarning, adminForced);
        message = Loc.GetString("rmc-weather-command-started",
            ("weather", GetEventDisplayName(weatherEvent)),
            ("map", mapId));
        return true;
    }

    public bool TryEndWeather(MapId mapId, out string message)
    {
        if (!TryGetWeatherCycle(mapId, out var ent))
        {
            message = Loc.GetString("rmc-weather-command-no-cycle", ("map", mapId));
            return false;
        }

        if (ent.Comp.State is not (RMCWeatherCycleState.Warning or RMCWeatherCycleState.Running))
        {
            message = Loc.GetString("rmc-weather-command-no-active", ("map", mapId));
            return false;
        }

        EndWeather(ent);
        message = Loc.GetString("rmc-weather-command-ended", ("map", mapId));
        return true;
    }

    public string GetWeatherStatus(MapId mapId)
    {
        if (!TryGetWeatherCycle(mapId, out var ent))
            return Loc.GetString("rmc-weather-command-no-cycle", ("map", mapId));

        var status = Loc.GetString("rmc-weather-command-status",
            ("map", mapId),
            ("state", ent.Comp.State));
        if (TryGetCurrentEvent(ent.Comp, out var weatherEvent))
        {
            status = Loc.GetString("rmc-weather-command-status-event",
                ("status", status),
                ("weather", GetEventDisplayName(weatherEvent)),
                ("seconds", (int) Math.Max(ent.Comp.EventRemaining.TotalSeconds, 0)));
        }

        return Loc.GetString(ent.Comp.FirstDropComplete
                ? "rmc-weather-command-status-first-drop-complete"
                : "rmc-weather-command-status-waiting-first-drop",
            ("status", status));
    }

    public IEnumerable<(string Value, string Hint)> GetWeatherEventCompletionOptions(MapId mapId)
    {
        if (!TryGetWeatherCycle(mapId, out var ent))
            yield break;

        for (var i = 0; i < ent.Comp.WeatherEvents.Count; i++)
        {
            var weatherEvent = ent.Comp.WeatherEvents[i];
            yield return (i.ToString(), GetWeatherEventCompletionHint(weatherEvent));
        }
    }

    private string GetWeatherEventCompletionHint(RMCWeatherEvent weatherEvent)
    {
        return $"{GetEventDisplayName(weatherEvent)} - {weatherEvent.ScreenOverlay}, {FormatWeatherDuration(weatherEvent.Duration)}";
    }

    private static string FormatWeatherDuration(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
            return "permanent";

        var totalSeconds = (int) Math.Ceiling(duration.TotalSeconds);
        var minutes = totalSeconds / 60;
        var seconds = totalSeconds % 60;

        if (minutes > 0 && seconds > 0)
            return $"{minutes}m {seconds}s";

        if (minutes > 0)
            return $"{minutes}m";

        return $"{seconds}s";
    }

    public bool CanWeatherAffectArea(EntityUid uid, MapGridComponent grid, TileRef tileRef, RoofComponent? roofComp = null)
    {
        // Roofs and area data are the map-level gates; RMC blockers are local props placed on affected tiles.
        if (Resolve(uid, ref roofComp, false) && _roof.IsRooved((uid, grid, roofComp), tileRef.GridIndices))
            return false;

        if (!_area.IsWeatherEnabled((uid, grid), tileRef.GridIndices))
            return false;

        var anchoredEntities = _mapSystem.GetAnchoredEntities(uid, grid, tileRef.GridIndices);

        while (anchoredEntities.MoveNext(out var ent))
        {
            if (_blockQuery.HasComponent(ent.Value))
                return false;
        }

        return true;
    }

    public bool TryGetCurrentScreenOverlay(MapId mapId, out RMCWeatherScreenOverlay overlay)
    {
        overlay = RMCWeatherScreenOverlay.None;

        // More than one cycle can exist on a map; the strongest active overlay owns the screen restriction.
        var weatherQuery = EntityQueryEnumerator<RMCWeatherCycleComponent>();
        while (weatherQuery.MoveNext(out var uid, out var cycle))
        {
            if (Transform(uid).MapID != mapId ||
                cycle.State != RMCWeatherCycleState.Running ||
                cycle.CurrentScreenOverlay == RMCWeatherScreenOverlay.None ||
                (byte) cycle.CurrentScreenOverlay <= (byte) overlay)
            {
                continue;
            }

            overlay = cycle.CurrentScreenOverlay;
        }

        return overlay != RMCWeatherScreenOverlay.None;
    }

    public bool TryGetCurrentExamineRange(MapId mapId, out float range)
    {
        range = float.MaxValue;
        var found = false;

        // Examine range uses the clear vertical radius so server checks match what the player can see through.
        var weatherQuery = EntityQueryEnumerator<RMCWeatherCycleComponent>();
        while (weatherQuery.MoveNext(out var uid, out var cycle))
        {
            if (Transform(uid).MapID != mapId ||
                cycle.State != RMCWeatherCycleState.Running ||
                cycle.CurrentScreenOverlay == RMCWeatherScreenOverlay.None)
            {
                continue;
            }

            range = Math.Min(range, RMCWeatherScreenOverlayData.GetClearRange(cycle.CurrentScreenOverlay));
            found = true;
        }

        return found;
    }

    public bool IsWeatherExposed(EntityUid uid)
    {
        if (!TryComp(uid, out TransformComponent? xform))
            return false;

        return IsWeatherExposed(uid, xform.MapID);
    }

    public void HandleWeatherEffects(Entity<RMCWeatherCycleComponent> ent, RMCWeatherEvent weatherEvent)
    {
        if (weatherEvent.LightningChance <= 0 || weatherEvent.LightningEffects.Count <= 0)
            return;

        if (!_random.Prob(weatherEvent.LightningChance))
            return;

        EnsureComp<RMCAmbientLightComponent>(ent, out var lightComp);
        EnsureComp<MapLightComponent>(ent, out var mapLightComp);

        // The lightning color sequences animate black to black, so skip if something else is already driving light.
        if (lightComp.IsAnimating || mapLightComp.AmbientLightColor != Color.Black)
            return;

        var lightningEffect = _rmcLight.ProcessPrototype(_random.Pick(weatherEvent.LightningEffects));
        _rmcLight.SetColor((ent, lightComp), lightningEffect, weatherEvent.LightningDuration);

        _audio.PlayGlobal(_audio.ResolveSound(weatherEvent.LightningSound), Filter.BroadcastMap(Transform(ent).MapID), true);
    }

    public bool IsRMCWeatherBlocked(MapId mapId, Vector2 position)
    {
        // RMC blockers use sprite bounds, allowing small shelters to block weather without changing whole tiles.
        _weatherBlockers.Clear();
        var radius = RMCWeatherConstants.BlockerLookupRadius;
        var bounds = new Box2(
            position - new Vector2(radius, radius),
            position + new Vector2(radius, radius));
        _lookup.GetEntitiesIntersecting(mapId, bounds, _weatherBlockers, LookupFlags.Static | LookupFlags.Approximate);

        foreach (var blocker in _weatherBlockers)
        {
            var uid = blocker.Owner;
            if (!TryComp(uid, out TransformComponent? xform))
                continue;

            var blockerBounds = _lookup.GetAABBNoContainer(uid,
                _transform.GetWorldPosition(xform),
                _transform.GetWorldRotation(xform));

            if (blockerBounds.Contains(position))
                return true;
        }

        return false;
    }

    public RMCWeatherOverylayData? GetMapWeatherOverlayData(EntityUid mapUid)
    {
        if (!TryComp(mapUid, out RMCWeatherCycleComponent? cycle))
            return null;

        return cycle.CurrentDisplayData;
    }

    public RMCWeatherOverylayData? GetMapWeatherOverlayData(MapId mapId)
    {
        if (!_mapSystem.TryGetMap(mapId, out var mapUid))
            return null;

        return GetMapWeatherOverlayData(mapUid.Value);
    }

    public float GetWeatherStrength(Entity<WeatherComponent?> map)
    {
        if (!Resolve(map, ref map.Comp, false))
            return 0f;

        var strength = 0f;
        foreach (var data in map.Comp.Weather.Values)
        {
            strength = MathF.Max(strength, _weather.GetPercent(data, map));
        }

        return Math.Clamp(strength, 0f, 1f);
    }

    public float GetWeatherStrength(MapId mapId)
    {
        if (!_mapSystem.TryGetMap(mapId, out var mapUid))
            return 0f;

        return GetWeatherStrength(mapUid.Value);
    }

    /// <summary>
    ///     Walks the tiles between two points and returns how much rain lies between them,
    ///     in "tiles of full-density rain".
    /// </summary>
    /// <param name="from">Start position</param>
    /// <param name="to">End position</param>
    /// <param name="stopAt">Return as soon as the total reaches this, since the caller only needs to know it was exceeded.</param>
    /// <param name="stepSize">How long each probe step should be. Smaller is more accurate but more expensive</param>
    public float MeasureWeather(
        MapCoordinates fromCoords,
        MapCoordinates toCoords,
        float stopAt = float.PositiveInfinity,
        float stepSize = 0.5f)
    {
        // Ensure coords on the same map
        if (fromCoords.MapId != toCoords.MapId)
            return 0f;

        var weatherStrength = GetWeatherStrength(fromCoords.MapId);
        if (weatherStrength <= 0.01f)
            return 0f;

        var from = fromCoords.Position;
        var to = toCoords.Position;
        var delta = to - from;
        var length = delta.Length();
        if (length <= 0.0001f)
            return 0f;

        var bounds = new Box2(
            Vector2.Min(fromCoords.Position, toCoords.Position),
            Vector2.Max(fromCoords.Position, toCoords.Position)).Enlarged(0.5f);

        _gridResults.Clear();
        _mapSystem.FindGridsIntersecting(fromCoords.MapId, bounds, ref _gridResults, approx: true);

        // Grids with fewer chunks take priority for figuring out weather on the tile, in cases of overlap
        _gridResults.Sort((a, b) => a.Comp.ChunkCount.CompareTo(b.Comp.ChunkCount));

        _gridInverseMatricies.Clear();
        foreach (var grid in _gridResults)
        {
            _gridInverseMatricies[grid] = _transform.GetInvWorldMatrix(grid);
        }

        var steps = Math.Max(1, (int)MathF.Ceiling(length / MathF.Max(stepSize, 0.05f)));
        var segment = length / steps; // equal segments, so there is no short, badly weighted last one
        var dir = delta / length;

        var rain = 0f;
        for (var i = 0; i < steps; i++)
        {
            var point = from + dir * ((i + 0.5f) * segment);
            var density = CanContainWeather(point, _gridResults, _gridInverseMatricies) ? 1f : 0f;
            rain += density * segment * weatherStrength;

            if (rain >= stopAt)
                break;
        }

        return rain;
    }

    private bool CanContainWeather(Vector2 world, List<Entity<MapGridComponent>> grids, Dictionary<EntityUid, Matrix3x2> gridInverseMatricies)
    {
        foreach (var grid in grids)
        {
            var local = Vector2.Transform(world, gridInverseMatricies[grid]);
            var index = new Vector2i((int)MathF.Floor(local.X), (int)MathF.Floor(local.Y));

            if (!_mapSystem.TryGetTileRef(grid, grid, index, out var tileRef) || tileRef.Tile.IsEmpty)
                continue;

            return CanWeatherAffectArea(grid, grid, tileRef);
        }

        return false;
    }

    public bool IsWeatherOccluded(MapCoordinates fromCoords, MapCoordinates toCoords, float margin = 0.2f)
    {
        if (fromCoords.MapId != toCoords.MapId
            || fromCoords.MapId == MapId.Nullspace)
            return false;

        // ideally looking up weather data would be faster in the first place,
        // but this cache is for situations where someone is checking for occlusion on many items at the same time.
        // for example, a massive pile of items being right clicked won't cause thousands of measurements every tick
        // on the client
        if (_timing.CurTick != _lastCacheClearTick)
        {
            _weatherOcclusionCache.Clear();
            _lastCacheClearTick = _timing.CurTick;
        }

        var fromKey = (Vector2i)(fromCoords.Position / WeatherOcclusionCacheCellSize);
        var toKey = (Vector2i)(toCoords.Position / WeatherOcclusionCacheCellSize);
        var key = new WeatherOcclusionKey(fromCoords.MapId, fromKey, toKey);

        if (_weatherOcclusionCache.TryGetValue(key, out var weatherOcclusion))
            return weatherOcclusion;

        var result = false;
        if (GetMapWeatherOverlayData(fromCoords.MapId) is { } overlayData)
        {
            var weatherOccludeDistance = overlayData.TintMaxDistance + margin;
            var weatherAmount = MeasureWeather(fromCoords, toCoords, stopAt: weatherOccludeDistance);
            if (weatherAmount >= weatherOccludeDistance)
                result = true;
        }

        _weatherOcclusionCache[key] = result;

        return result;
    }

    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        // Weather cycles are server-owned and progress through idle -> warning -> running -> cooldown.
        var delta = TimeSpan.FromSeconds(frameTime);
        var weatherQuery = EntityQueryEnumerator<RMCWeatherCycleComponent>();

        while (weatherQuery.MoveNext(out var uid, out var cycle))
        {
            if (cycle.WeatherEvents.Count <= 0)
                continue;

            switch (cycle.State)
            {
                case RMCWeatherCycleState.Idle:
                    UpdateIdle((uid, cycle), delta);
                    break;
                case RMCWeatherCycleState.Warning:
                    UpdateWarning((uid, cycle), delta);
                    break;
                case RMCWeatherCycleState.Running:
                    UpdateRunning((uid, cycle), delta);
                    break;
                case RMCWeatherCycleState.Cooldown:
                    UpdateCooldown((uid, cycle), delta);
                    break;
            }
        }
    }

    private void UpdateIdle(Entity<RMCWeatherCycleComponent> ent, TimeSpan delta)
    {
        // Idle waits for the next random check, then rolls one configured map event.
        ent.Comp.CheckCooldown -= delta;
        if (ent.Comp.CheckCooldown > TimeSpan.Zero)
            return;

        if (!_random.Prob(Math.Clamp(ent.Comp.StartChance, 0, 1)))
        {
            ent.Comp.CheckCooldown = GetCheckDelay(ent.Comp);
            Dirty(ent);
            return;
        }

        StartWarning(ent, _random.Next(ent.Comp.WeatherEvents.Count));
    }

    private void UpdateWarning(Entity<RMCWeatherCycleComponent> ent, TimeSpan delta)
    {
        // Warning gives sirens and faction announcements time to play before the WeatherPrototype starts.
        ent.Comp.WarningRemaining -= delta;
        if (ent.Comp.WarningRemaining > TimeSpan.Zero)
            return;

        StartWeather(ent);
    }

    private void UpdateRunning(Entity<RMCWeatherCycleComponent> ent, TimeSpan delta)
    {
        // Running owns visuals, lightning, gameplay effects, and optional decal cleaning for one event.
        if (!TryGetCurrentEvent(ent.Comp, out var weatherEvent))
        {
            EndWeather(ent);
            return;
        }

        if (weatherEvent.Duration > TimeSpan.Zero)
        {
            ent.Comp.EventRemaining -= delta;
            if (ent.Comp.EventRemaining <= TimeSpan.Zero)
            {
                EndWeather(ent);
                return;
            }
        }

        ent.Comp.LightningCooldown -= delta;
        if (ent.Comp.LightningCooldown <= TimeSpan.Zero)
        {
            HandleWeatherEffects(ent, weatherEvent);
            ent.Comp.LightningCooldown = weatherEvent.LightningCooldownDuration;
        }

        UpdateWeatherWork(ent, weatherEvent, delta);
    }

    private void UpdateCooldown(Entity<RMCWeatherCycleComponent> ent, TimeSpan delta)
    {
        // Cooldown keeps random weather from restarting immediately after an event ends.
        ent.Comp.CheckCooldown -= delta;
        if (ent.Comp.CheckCooldown > TimeSpan.Zero)
            return;

        ent.Comp.State = RMCWeatherCycleState.Idle;
        ent.Comp.CheckCooldown = TimeSpan.Zero;
        Dirty(ent);
    }

    private void StartWarning(Entity<RMCWeatherCycleComponent> ent, int eventIndex)
    {
        ent.Comp.CurrentEventIndex = eventIndex;
        ent.Comp.ForcedEvent = null;
        ent.Comp.AdminForcedEvent = false;
        ent.Comp.WarningRemaining = ent.Comp.WarnTime;
        ent.Comp.State = RMCWeatherCycleState.Warning;
        if (ent.Comp.WarningRemaining > TimeSpan.Zero)
            SendWeatherWarning(ent, ent.Comp.WeatherEvents[eventIndex]);
        Dirty(ent);

        if (ent.Comp.WarningRemaining <= TimeSpan.Zero)
            StartWeather(ent);
    }

    private void StartWarning(Entity<RMCWeatherCycleComponent> ent, RMCWeatherEvent weatherEvent, bool skipWarning, bool adminForced)
    {
        ent.Comp.CurrentEventIndex = null;
        ent.Comp.ForcedEvent = weatherEvent;
        ent.Comp.AdminForcedEvent = adminForced;
        ent.Comp.WarningRemaining = skipWarning ? TimeSpan.Zero : ent.Comp.WarnTime;
        ent.Comp.State = RMCWeatherCycleState.Warning;
        if (ent.Comp.WarningRemaining > TimeSpan.Zero)
            SendWeatherWarning(ent, weatherEvent);
        Dirty(ent);

        if (ent.Comp.WarningRemaining <= TimeSpan.Zero)
            StartWeather(ent);
    }

    private void StartWeather(Entity<RMCWeatherCycleComponent> ent)
    {
        if (!TryGetCurrentEvent(ent.Comp, out var weatherEvent))
        {
            ent.Comp.State = RMCWeatherCycleState.Idle;
            ent.Comp.CurrentScreenOverlay = RMCWeatherScreenOverlay.None;
            ent.Comp.CheckCooldown = GetCheckDelay(ent.Comp);
            Dirty(ent);
            return;
        }

        BeginWeather(ent, weatherEvent, ent.Comp.AdminForcedEvent);
    }

    private void BeginWeather(Entity<RMCWeatherCycleComponent> ent, RMCWeatherEvent weatherEvent, bool adminForced)
    {
        if (!_proto.TryIndex(weatherEvent.WeatherType, out var weatherProto))
        {
            Log.Error($"Unable to find RMC weather prototype {weatherEvent.WeatherType} for {ToPrettyString(ent)}.");
            ent.Comp.State = RMCWeatherCycleState.Idle;
            ent.Comp.CurrentScreenOverlay = RMCWeatherScreenOverlay.None;
            ent.Comp.CheckCooldown = GetCheckDelay(ent.Comp);
            Dirty(ent);
            return;
        }

        var mapId = Transform(ent).MapID;
        var endTime = weatherEvent.Duration > TimeSpan.Zero
            ? _timing.CurTime + weatherEvent.Duration
            : (TimeSpan?) null;
        ent.Comp.State = RMCWeatherCycleState.Running;
        ent.Comp.CurrentScreenOverlay = weatherEvent.ScreenOverlay;
        ent.Comp.EventRemaining = weatherEvent.Duration;
        ent.Comp.LightningCooldown = TimeSpan.Zero;
        ent.Comp.EffectCooldown = WeatherEffectInterval;
        ent.Comp.CleanCooldown = WeatherCleanInterval;
        ent.Comp.EventStartedAt = _timing.CurTime;
        ent.Comp.AdminForcedEvent = adminForced;
        ent.Comp.CurrentDisplayData = weatherEvent.DisplayData;
        // One-shot weather interactions, like acid dilution, key off this to avoid shrinking every effect tick.
        ent.Comp.EventSequence++;
        _weather.SetWeather(mapId, weatherProto, endTime);
        Dirty(ent);

        var ev = new RMCWeatherStartedEvent(
            mapId,
            GetEventDisplayName(weatherEvent),
            weatherEvent.Duration > TimeSpan.Zero ? weatherEvent.Duration : null,
            adminForced);
        RaiseLocalEvent(ref ev);
    }

    private void EndWeather(Entity<RMCWeatherCycleComponent> ent)
    {
        _weatherWork.Remove(ent);
        var mapId = Transform(ent).MapID;
        var hasEvent = TryGetCurrentEvent(ent.Comp, out var weatherEvent);
        var elapsed = hasEvent && ent.Comp.EventStartedAt > TimeSpan.Zero
            ? _timing.CurTime - ent.Comp.EventStartedAt
            : (TimeSpan?) null;
        var adminForced = ent.Comp.AdminForcedEvent;

        _weather.SetWeather(mapId, null, null);
        ent.Comp.State = RMCWeatherCycleState.Cooldown;
        ent.Comp.CurrentScreenOverlay = RMCWeatherScreenOverlay.None;
        ent.Comp.CurrentEventIndex = null;
        ent.Comp.ForcedEvent = null;
        ent.Comp.AdminForcedEvent = false;
        ent.Comp.CheckCooldown = ent.Comp.MinTimeBetweenEvents;
        ent.Comp.WarningRemaining = TimeSpan.Zero;
        ent.Comp.EventRemaining = TimeSpan.Zero;
        ent.Comp.LightningCooldown = TimeSpan.Zero;
        ent.Comp.EffectCooldown = WeatherEffectInterval;
        ent.Comp.CleanCooldown = WeatherCleanInterval;
        ent.Comp.EventStartedAt = TimeSpan.Zero;
        ent.Comp.CurrentDisplayData = null;
        Dirty(ent);

        if (hasEvent)
        {
            var ev = new RMCWeatherEndedEvent(mapId, GetEventDisplayName(weatherEvent), elapsed, adminForced);
            RaiseLocalEvent(ref ev);
        }
    }

    private bool TryGetWeatherCycle(MapId mapId, out Entity<RMCWeatherCycleComponent> cycle)
    {
        var weatherQuery = EntityQueryEnumerator<RMCWeatherCycleComponent>();
        while (weatherQuery.MoveNext(out var uid, out var comp))
        {
            if (Transform(uid).MapID != mapId)
                continue;

            cycle = (uid, comp);
            return true;
        }

        cycle = default;
        return false;
    }

    private bool TryGetWeatherEvent(RMCWeatherCycleComponent cycle, string eventKey, out RMCWeatherEvent weatherEvent, out string message)
    {
        weatherEvent = default!;
        if (!int.TryParse(eventKey, out var index))
        {
            message = Loc.GetString("rmc-weather-command-event-index-integer");
            return false;
        }

        if (index >= 0 && index < cycle.WeatherEvents.Count)
        {
            weatherEvent = cycle.WeatherEvents[index];
            message = string.Empty;
            return true;
        }

        message = Loc.GetString("rmc-weather-command-index-out-of-range", ("index", index));
        return false;
    }

    private string GetEventDisplayName(RMCWeatherEvent weatherEvent)
    {
        return GetLocalizedDisplayName(weatherEvent) ?? weatherEvent.Name;
    }

    private string? GetLocalizedDisplayName(RMCWeatherEvent weatherEvent)
    {
        if (weatherEvent.DisplayName == null)
            return null;

        return Loc.TryGetString(weatherEvent.DisplayName, out var localized)
            ? localized
            : weatherEvent.DisplayName;
    }

    private bool TryGetCurrentEvent(RMCWeatherCycleComponent cycle, out RMCWeatherEvent weatherEvent)
    {
        weatherEvent = default!;
        if (cycle.ForcedEvent != null)
        {
            weatherEvent = cycle.ForcedEvent;
            return true;
        }

        if (cycle.CurrentEventIndex is not { } index ||
            index < 0 ||
            index >= cycle.WeatherEvents.Count)
        {
            return false;
        }

        weatherEvent = cycle.WeatherEvents[index];
        return true;
    }

    private TimeSpan GetCheckDelay(RMCWeatherCycleComponent cycle)
    {
        // Resolve omitted settings here so the map serializer retains explicitly configured values.
        var delay = cycle.MinTimeBetweenChecks ?? DefaultMinTimeBetweenChecks;
        var variance = cycle.MinCheckVariance ?? DefaultMinCheckVariance;
        if (variance > TimeSpan.Zero)
            delay += _random.Next(variance) - TimeSpan.FromTicks(variance.Ticks / 2);

        return delay > TimeSpan.Zero ? delay : TimeSpan.Zero;
    }

    private void SendWeatherWarning(Entity<RMCWeatherCycleComponent> ent, RMCWeatherEvent weatherEvent)
    {
        if (weatherEvent.WarningMode == RMCWeatherWarningMode.None)
            return;

        var mapId = Transform(ent).MapID;
        if (weatherEvent.WarningMode == RMCWeatherWarningMode.SirenOnly)
        {
            if (TryPlayPhysicalWeatherSirens(mapId, weatherEvent))
                return;

            if (weatherEvent.WarningSound is { } fallbackSound)
            {
                Log.Warning($"No RMC weather sirens of kind {weatherEvent.WarningSirenKind?.ToString() ?? "<unset>"} found on map {mapId} for {weatherEvent.Name}; playing global fallback warning sound and faction warnings.");
                _audio.PlayGlobal(_audio.ResolveSound(fallbackSound), Filter.BroadcastMap(mapId), true);
            }

            SendFactionWeatherWarnings(mapId, weatherEvent);
            return;
        }

        if (weatherEvent.WarningSound is { } warningSound)
            _audio.PlayGlobal(_audio.ResolveSound(warningSound), Filter.BroadcastMap(mapId), true);

        SendFactionWeatherWarnings(mapId, weatherEvent);
    }

    private void SendFactionWeatherWarnings(MapId mapId, RMCWeatherEvent weatherEvent)
    {
        var displayName = GetEventDisplayName(weatherEvent);
        var ev = new RMCWeatherFactionWarningEvent(mapId, displayName);
        RaiseLocalEvent(ref ev);

        bool IsOnWeatherMap(EntityUid uid) =>
            TryComp(uid, out TransformComponent? xform) &&
            xform.MapID == mapId;

        var marineMessage = Loc.GetString("rmc-weather-warning-marine", ("weather", displayName));
        var marineFilter = Filter.Empty().AddWhereAttachedEntity(e =>
            IsOnWeatherMap(e) &&
            HasComp<MarineComponent>(e));

        _marineAnnounce.AnnounceToMarines(marineMessage, MarineWeatherWarningSound, marineFilter);

        var xenoMessage = Loc.GetString("rmc-weather-warning-xeno", ("weather", displayName));
        var xenoFilter = Filter.Empty().AddWhereAttachedEntity(e =>
            IsOnWeatherMap(e) &&
            HasComp<XenoComponent>(e));

        _xenoAnnounce.Announce(default,
            xenoFilter,
            xenoMessage,
            _xenoAnnounce.WrapHive(xenoMessage),
            XenoWeatherWarningSound,
            includeGhosts: false);
    }

    private bool TryPlayPhysicalWeatherSirens(MapId mapId, RMCWeatherEvent weatherEvent)
    {
        if (weatherEvent.WarningSirenKind is not { } sirenKind)
            return false;

        var played = false;
        var popupRecipients = new Dictionary<ICommonSession, (EntityUid Recipient, string Message, float DistanceSquared)>();
        var query = EntityQueryEnumerator<RMCWeatherSirenComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var siren, out var xform))
        {
            if (xform.MapID != mapId || siren.Kind != sirenKind)
                continue;

            _audio.PlayPvs(siren.WarningSound, uid);
            AddWeatherSirenPopupRecipients(uid, siren, xform, popupRecipients);
            played = true;
        }

        foreach (var (session, popup) in popupRecipients)
        {
            _popup.PopupEntity(popup.Message,
                popup.Recipient,
                session,
                PopupType.LargeCaution);
        }

        return played;
    }

    private void AddWeatherSirenPopupRecipients(
        EntityUid sirenUid,
        RMCWeatherSirenComponent siren,
        TransformComponent sirenXform,
        Dictionary<ICommonSession, (EntityUid Recipient, string Message, float DistanceSquared)> popupRecipients)
    {
        var sirenCoords = _transform.GetMapCoordinates(sirenXform);
        var sirenPos = sirenCoords.Position;
        var filter = Filter.Empty()
            .AddInRange(sirenCoords, WeatherSirenPopupRange, entMan: EntityManager)
            .RemoveWhereAttachedEntity(HasComp<GhostComponent>);
        foreach (var session in filter.Recipients)
        {
            if (session.AttachedEntity is not { } recipient ||
                !TryComp(recipient, out TransformComponent? recipientXform) ||
                recipientXform.MapID != sirenXform.MapID)
            {
                continue;
            }

            var distanceSquared = (_transform.GetWorldPosition(recipientXform) - sirenPos).LengthSquared();
            if (popupRecipients.TryGetValue(session, out var existing) &&
                existing.DistanceSquared <= distanceSquared)
            {
                continue;
            }

            popupRecipients[session] = (
                recipient,
                Loc.GetString(siren.WarningMessage, ("siren", sirenUid)),
                distanceSquared);
        }
    }

    private bool TryMarkAcidDiluted(EntityUid uid, int eventSequence)
    {
        if (TryComp(uid, out RMCWeatherDilutedAcidComponent? weatherAcid) &&
            weatherAcid.LastWeatherSequence == eventSequence)
        {
            return false;
        }

        weatherAcid ??= EnsureComp<RMCWeatherDilutedAcidComponent>(uid);

        weatherAcid.LastWeatherSequence = eventSequence;
        return true;
    }

    private bool CanShowWeatherEffectMessage(EntityUid uid, RMCWeatherEvent weatherEvent)
    {
        if (weatherEvent.EffectMessage == null)
            return false;

        // The chance stays low, but the per-mob cooldown prevents back-to-back popup rolls from stacking.
        if (TryComp(uid, out RMCWeatherEffectPopupCooldownComponent? cooldown) &&
            cooldown.NextPopupAt > _timing.CurTime)
        {
            return false;
        }

        if (!_random.Prob(Math.Clamp(weatherEvent.EffectMessageChance, 0, 1)))
            return false;

        cooldown ??= EnsureComp<RMCWeatherEffectPopupCooldownComponent>(uid);
        cooldown.NextPopupAt = _timing.CurTime + _random.Next(WeatherEffectMessageMinDelay, WeatherEffectMessageMaxDelay);
        return true;
    }

    private bool IsWeatherExposed(EntityUid uid, MapId mapId)
    {
        // Exposure combines the entity's mover tile with RMC partial blockers such as weather cover props.
        if (!TryGetWeatherTile(uid, mapId, out var grid, out var tile))
            return false;

        if (IsRMCWeatherBlocked(mapId, _transform.GetMapCoordinates(uid).Position))
            return false;

        return _weather.CanWeatherAffect(grid.Owner, grid.Comp, tile);
    }

    private bool TryGetWeatherTile(EntityUid uid, MapId mapId, out Entity<MapGridComponent> grid, out TileRef tile)
    {
        grid = default;
        tile = default;

        var coords = _transform.GetMoverCoordinates(uid);
        if (_transform.GetGrid(coords) is not { } gridUid ||
            !TryComp(gridUid, out MapGridComponent? gridComp) ||
            Transform(gridUid).MapID != mapId ||
            !_mapSystem.TryGetTileRef(gridUid, gridComp, coords, out tile))
        {
            return false;
        }

        grid = (gridUid, gridComp);
        return true;
    }
    private readonly record struct WeatherOcclusionKey(
        MapId MapId,
        Vector2i From,
        Vector2i To);
}
