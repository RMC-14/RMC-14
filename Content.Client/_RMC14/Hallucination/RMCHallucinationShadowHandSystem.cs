using System.Numerics;
using Content.Shared._RMC14.Hallucination;
using Content.Shared._RMC14.Hallucination.Events;
using Content.Shared.Camera;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Client.ComponentTrees;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._RMC14.Hallucination;

public sealed partial class RMCHallucinationShadowHandSystem : EntitySystem
{
    public const int MaxSegments = 24;

    private static readonly float[] FingerAngles = { -60, -25, -8, 9, 26 };
    private static readonly float[] FingerLengths = { 0.75f, 0.85f, 1, 0.95f, 0.8f };

    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private IComponentFactory _compFactory = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private LightTreeSystem _lightTree = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private IOverlayManager _overlays = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedCameraRecoilSystem _recoil = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    public readonly List<ShadowHand> Hands = new();

    private readonly List<Entity<SharedPointLightComponent, TransformComponent>> _lights = new();
    private readonly List<Angle> _angles = new();
    private readonly Dictionary<EntityUid, AffectedLight> _affected = new();
    private readonly List<EntityUid> _affectedRemove = new();
    private readonly HashSet<EntityUid> _released = new();
    private RMCHallucinationShadowHandComponent? _lightSettings;
    private float _dim;
    private TimeSpan _nextLightScan;
    private RMCHallucinationShadowHandOverlay _overlay = default!;
    private EntityUid? _owner;

    public override void Initialize()
    {
        SubscribeNetworkEvent<RMCHallucinationShadowHandEvent>(OnShadowHand);
        SubscribeNetworkEvent<RoundRestartCleanupEvent>(OnRoundRestart);

        _overlay = new RMCHallucinationShadowHandOverlay(this);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        Clear();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent ev)
    {
        Clear();
    }

    private void OnShadowHand(RMCHallucinationShadowHandEvent ev)
    {
        if (_player.LocalEntity is not { } local ||
            !_prototypes.TryIndex(ev.Hallucination, out var prototype) ||
            !prototype.TryComp(out RMCHallucinationShadowHandComponent? settings, _compFactory))
        {
            return;
        }

        var player = _transform.GetMapCoordinates(local);
        if (player.MapId == MapId.Nullspace)
            return;

        var ambient = Luminance(CompOrNull<MapLightComponent>(_map.GetMapOrInvalid(player.MapId))?.AmbientLightColor ?? Color.Black);
        if (ambient >= settings.Darkness)
            return;

        var count = _random.Next(settings.HandsMin, settings.HandsMax + 1);
        var time = _timing.CurTime;
        _angles.Clear();
        for (var i = 0; i < settings.Candidates && _angles.Count < count; i++)
        {
            var angle = _random.NextAngle();
            if (TooClose(angle, settings.MinSpread))
                continue;

            var distance = _random.NextFloat(settings.MinDistance, settings.MaxDistance);
            var origin = new MapCoordinates(player.Position + angle.ToVec() * distance, player.MapId);
            if (!IsOpenFloor(origin) ||
                !_examine.InRangeUnOccluded(player, origin, distance + 0.5f, null) ||
                ambient + LightAt(origin) >= settings.Darkness)
            {
                continue;
            }

            _angles.Add(angle);
            var stagger = _angles.Count == 1 ? TimeSpan.Zero : _random.Next(TimeSpan.Zero, settings.StaggerMax);
            var start = time + stagger;
            Hands.Add(new ShadowHand(settings, player.MapId, origin.Position, start, _random.NextFloat(0, 100))
            {
                StateStart = start,
            });
        }

        if (Hands.Count == 0)
            return;

        _owner = local;
        if (!_overlays.HasOverlay<RMCHallucinationShadowHandOverlay>())
            _overlays.AddOverlay(_overlay);
    }

    private bool TooClose(Angle angle, float minSpread)
    {
        foreach (var other in _angles)
        {
            if (Math.Abs(Angle.ShortestDistance(angle, other).Degrees) < minSpread)
                return true;
        }

        return false;
    }

    private bool IsOpenFloor(MapCoordinates coordinates)
    {
        if (!_map.TryFindGridAt(coordinates, out var gridUid, out var grid))
            return false;

        var indices = _map.WorldToTile(gridUid, grid, coordinates.Position);
        if (!_map.TryGetTileRef(gridUid, grid, indices, out var tile) || _turf.IsSpace(tile))
            return false;

        return !_turf.IsTileBlocked(gridUid, indices, CollisionGroup.Impassable, grid);
    }

    private float LightAt(MapCoordinates coordinates)
    {
        _lights.Clear();
        _lightTree.QueryAabb(_lights, coordinates.MapId, Box2.CenteredAround(coordinates.Position, new Vector2(0.1f)));

        var total = 0f;
        foreach (var (_, light, xform) in _lights)
        {
            if (!light.Enabled || light.Radius <= 0)
                continue;

            var lightPosition = _transform.GetWorldPosition(xform) + light.Offset;
            var distance = (coordinates.Position - lightPosition).Length();
            if (distance >= light.Radius)
                continue;

            if (light.CastShadows &&
                !_examine.InRangeUnOccluded(new MapCoordinates(lightPosition, coordinates.MapId), coordinates, light.Radius, null))
            {
                continue;
            }

            var falloff = 1 - distance / light.Radius;
            total += light.Energy * Luminance(light.Color) * falloff * falloff;
        }

        return total;
    }

    private static float Luminance(Color color)
    {
        return color.R * 0.2126f + color.G * 0.7152f + color.B * 0.0722f;
    }

    public override void FrameUpdate(float frameTime)
    {
        var time = _timing.CurTime;
        UpdateLights(time, frameTime);

        if (Hands.Count == 0)
            return;

        if (_player.LocalEntity is not { } local || local != _owner)
        {
            Clear();
            return;
        }

        var player = _transform.GetMapCoordinates(local);
        var seconds = (float) time.TotalSeconds;
        for (var i = Hands.Count - 1; i >= 0; i--)
        {
            var hand = Hands[i];
            if (time < hand.Start)
                continue;

            if (player.MapId != hand.Map)
            {
                Hands.RemoveAt(i);
                continue;
            }

            if (!UpdateHand(local, hand, player.Position, time, frameTime))
            {
                Hands.RemoveAt(i);
                continue;
            }

            BuildSegments(hand, seconds);
        }

        if (Hands.Count == 0)
            _overlays.RemoveOverlay(_overlay);
    }

    private bool UpdateHand(EntityUid local, ShadowHand hand, Vector2 player, TimeSpan time, float frameTime)
    {
        var settings = hand.Settings;
        var toPlayer = player - hand.Origin;
        var distance = toPlayer.Length();
        hand.Distance = distance;
        var elapsed = (float) (time - hand.Start).TotalSeconds;
        var inState = (float) (time - hand.StateStart).TotalSeconds;

        if (hand.State is not (ShadowHandState.Retract or ShadowHandState.Sink))
        {
            if (distance > 0.01f)
                hand.Direction = toPlayer / distance;

            if (distance > settings.MaxReach)
                SetState(hand, ShadowHandState.Retract, time);
        }

        switch (hand.State)
        {
            case ShadowHandState.Emerge:
            {
                var grow = (float) settings.PoolGrow.TotalSeconds;
                hand.Pool = MathF.Min(1, hand.Pool + frameTime / grow);
                if (inState >= grow * 0.5f)
                    hand.EyeOpen = MathF.Min(1, hand.EyeOpen + frameTime * 4);

                if (inState >= settings.EyesLead.TotalSeconds)
                    SetState(hand, ShadowHandState.Reach, time);

                break;
            }
            case ShadowHandState.Reach:
            {
                hand.Pool = 1;
                hand.EyeOpen = 1;
                var pause = Math.Clamp(MathF.Sin(inState * 1.9f + hand.Seed) * 1.5f + 0.5f, 0, 1);
                hand.Reach = MathF.Min(distance, hand.Reach + settings.Speed * (0.2f + 0.8f * pause) * frameTime);
                hand.Curl = 0.15f + 0.25f * (0.5f + 0.5f * MathF.Sin(inState * 4.5f + hand.Seed));

                if (elapsed > settings.Lifetime.TotalSeconds)
                    SetState(hand, ShadowHandState.Retract, time);
                else if (hand.Reach >= distance - settings.GrabRange)
                    SetState(hand, ShadowHandState.Lunge, time);

                break;
            }
            case ShadowHandState.Lunge:
            {
                hand.Reach = MathF.Min(distance, hand.Reach + settings.LungeSpeed * frameTime);
                hand.Curl = MathF.Min(1, hand.Curl + frameTime * 6);
                if (hand.Reach >= distance - 0.05f)
                {
                    Grab(local, hand);
                    SetState(hand, ShadowHandState.Hold, time);
                }

                break;
            }
            case ShadowHandState.Hold:
            {
                hand.Reach = distance;
                hand.Curl = 1;
                if (inState >= settings.Hold.TotalSeconds)
                    SetState(hand, ShadowHandState.Retract, time);

                break;
            }
            case ShadowHandState.Retract:
            {
                hand.Reach -= settings.RetractSpeed * frameTime;
                hand.Curl = MathF.Max(0.5f, hand.Curl - frameTime * 3);
                hand.EyeOpen = MathF.Max(0, hand.EyeOpen - frameTime * 2);
                if (hand.Reach <= 0)
                {
                    hand.Reach = 0;
                    SetState(hand, ShadowHandState.Sink, time);
                }

                break;
            }
            case ShadowHandState.Sink:
            {
                hand.EyeOpen = MathF.Max(0, hand.EyeOpen - frameTime * 4);
                hand.Pool -= frameTime / (float) settings.PoolShrink.TotalSeconds;
                if (hand.Pool <= 0)
                    return false;

                break;
            }
        }

        return true;
    }

    private static void SetState(ShadowHand hand, ShadowHandState state, TimeSpan time)
    {
        hand.State = state;
        hand.StateStart = time;
    }

    private void Grab(EntityUid local, ShadowHand hand)
    {
        var settings = hand.Settings;
        if (_hands.GetActiveItem(local) == null)
            _popup.PopupEntity(settings.GrabMessage, local, local, PopupType.MediumCaution);

        _audio.PlayGlobal(settings.GrabSound, Filter.Local(), false);
        _recoil.KickCamera(local, -hand.Direction * settings.Kick);
        RaiseNetworkEvent(new RMCHallucinationShadowHandGrabEvent(-hand.Direction));
    }

    private void UpdateLights(TimeSpan time, float frameTime)
    {
        var target = 0f;
        foreach (var hand in Hands)
        {
            if (hand.State is not (ShadowHandState.Reach or ShadowHandState.Lunge or ShadowHandState.Hold))
                continue;

            var settings = hand.Settings;
            _lightSettings = settings;
            var gap = hand.Distance - hand.Reach - settings.GrabRange;
            var range = MathF.Max(settings.DimDistance - settings.GrabRange, 0.01f);
            target = MathF.Max(target, Math.Clamp(1 - gap / range, 0, 1));
        }

        if (_lightSettings is not { } lightSettings)
            return;

        var step = lightSettings.DimRate * frameTime;
        _dim = target > _dim ? MathF.Min(target, _dim + step) : MathF.Max(target, _dim - step);

        if (_dim <= 0)
        {
            RestoreLights();
            return;
        }

        if (_player.LocalEntity is { } local && time >= _nextLightScan)
        {
            _nextLightScan = time + TimeSpan.FromSeconds(0.5);
            ScanLights(local, lightSettings.DimRange);
        }

        _affectedRemove.Clear();
        foreach (var affected in _affected.Values)
        {
            if (TerminatingOrDeleted(affected.Uid) || !_light.TryGetLight(affected.Uid, out var light))
            {
                _affectedRemove.Add(affected.Uid);
                continue;
            }

            if (!light.Enabled ||
                (affected.SetRadius is { } setRadius && !MathHelper.CloseTo(light.Radius, setRadius)))
            {
                RestoreLight(affected, light);
                _affectedRemove.Add(affected.Uid);
                continue;
            }

            var radius = affected.Radius * (1 - lightSettings.DimDepth * _dim);
            if (!MathHelper.CloseTo(light.Radius, radius))
                _light.SetRadius(affected.Uid, radius, light);

            affected.SetRadius = radius;
        }

        foreach (var uid in _affectedRemove)
        {
            _affected.Remove(uid);
            _released.Add(uid);
        }
    }

    private void ScanLights(EntityUid local, float range)
    {
        var xform = Transform(local);
        var position = _transform.GetMapCoordinates(local, xform);
        _lights.Clear();
        _lightTree.QueryAabb(_lights, position.MapId, Box2.CenteredAround(position.Position, new Vector2(range * 2)));
        foreach (var (uid, light, _) in _lights)
        {
            if (!light.Enabled || light.Radius <= 0 || _affected.ContainsKey(uid) || _released.Contains(uid))
                continue;

            _affected[uid] = new AffectedLight(uid, light.Radius);
        }
    }

    private void RestoreLight(AffectedLight affected, SharedPointLightComponent light)
    {
        if (affected.SetRadius is { } radius && MathHelper.CloseTo(light.Radius, radius))
            _light.SetRadius(affected.Uid, affected.Radius, light);
    }

    private void RestoreLights()
    {
        foreach (var affected in _affected.Values)
        {
            if (TerminatingOrDeleted(affected.Uid) || !_light.TryGetLight(affected.Uid, out var light))
                continue;

            RestoreLight(affected, light);
        }

        _affected.Clear();
        _released.Clear();
        _lightSettings = null;
        _dim = 0;
    }

    private void BuildSegments(ShadowHand hand, float time)
    {
        var settings = hand.Settings;
        hand.Count = 0;
        hand.BoundsMin = hand.Origin;
        hand.BoundsMax = hand.Origin;

        var margin = new Vector2(MathF.Max(settings.Thickness * 1.3f, settings.PoolRadius * 1.3f) + 0.35f);
        var length = MathF.Max(hand.Reach, 0);
        if (length >= 0.05f)
            BuildArm(hand, length, time);

        hand.BoundsMin -= margin;
        hand.BoundsMax += margin;
    }

    private void BuildArm(ShadowHand hand, float length, float time)
    {
        var settings = hand.Settings;
        var direction = hand.Direction;
        var normal = new Vector2(-direction.Y, direction.X);
        var joints = Math.Clamp(settings.Joints, 2, MaxSegments - 11);
        var straighten = hand.State is ShadowHandState.Lunge or ShadowHandState.Hold ? 0.3f : 1f;

        var previous = hand.Origin;
        var beforePrevious = hand.Origin - direction;
        var previousRadius = settings.Thickness;

        for (var j = 1; j <= joints; j++)
        {
            var fraction = j / (float) joints;
            var along = fraction * length;
            var envelope = MathF.Min(1, along) * MathF.Min(1, (length - along) / 0.6f + 0.15f);
            var lateral = (MathF.Sin(along * 2.6f - time * 3.2f + hand.Seed) +
                           0.5f * MathF.Sin(along * 5.3f + time * 1.7f + hand.Seed * 2)) *
                          settings.Wobble * envelope * straighten;

            var point = hand.Origin + direction * along + normal * lateral;
            var radius = MathHelper.Lerp(settings.Thickness, settings.WristThickness, fraction) * (j % 3 == 0 ? 1.3f : 1f);
            AddSegment(hand, previous, point, previousRadius, radius);

            beforePrevious = previous;
            previous = point;
            previousRadius = radius;
        }

        var wrist = previous;
        var wristDirection = wrist - beforePrevious;
        wristDirection = wristDirection.LengthSquared() > 0.000001f ? Vector2.Normalize(wristDirection) : direction;

        var palm = wrist + wristDirection * 0.08f;
        AddSegment(hand, wrist, palm, settings.WristThickness * 1.2f, 0.065f);

        var curl = hand.Curl;
        for (var k = 0; k < FingerAngles.Length; k++)
        {
            var spread = FingerAngles[k] * (1 - 0.55f * curl);
            var baseDirection = Rotate(wristDirection, spread);
            var start = palm + baseDirection * 0.05f;
            var fingerLength = settings.FingerLength * FingerLengths[k];
            var knuckle = start + baseDirection * fingerLength * 0.55f * (1 - 0.35f * curl);
            var bend = -MathF.Sign(FingerAngles[k]) * curl * 70;
            var tip = knuckle + Rotate(baseDirection, bend) * fingerLength * 0.45f * (1 - 0.5f * curl);

            AddSegment(hand, start, knuckle, 0.028f, 0.022f);
            AddSegment(hand, knuckle, tip, 0.022f, 0.014f);
        }
    }

    private static void AddSegment(ShadowHand hand, Vector2 start, Vector2 end, float radiusStart, float radiusEnd)
    {
        if (hand.Count >= MaxSegments)
            return;

        hand.SegmentStarts[hand.Count] = start;
        hand.SegmentEnds[hand.Count] = end;
        hand.RadiusStarts[hand.Count] = radiusStart;
        hand.RadiusEnds[hand.Count] = radiusEnd;
        hand.Count++;

        hand.BoundsMin = Vector2.Min(hand.BoundsMin, Vector2.Min(start, end));
        hand.BoundsMax = Vector2.Max(hand.BoundsMax, Vector2.Max(start, end));
    }

    private static Vector2 Rotate(Vector2 vector, float degrees)
    {
        var (sin, cos) = MathF.SinCos(MathHelper.DegreesToRadians(degrees));
        return new Vector2(cos * vector.X - sin * vector.Y, sin * vector.X + cos * vector.Y);
    }

    private void Clear()
    {
        Hands.Clear();
        RestoreLights();
        _owner = null;
        _overlays.RemoveOverlay(_overlay);
    }

    public sealed class ShadowHand(RMCHallucinationShadowHandComponent settings, MapId map, Vector2 origin, TimeSpan start, float seed)
    {
        public readonly RMCHallucinationShadowHandComponent Settings = settings;
        public readonly MapId Map = map;
        public readonly Vector2 Origin = origin;
        public readonly TimeSpan Start = start;
        public readonly float Seed = seed;

        public ShadowHandState State;
        public TimeSpan StateStart;
        public Vector2 Direction = Vector2.UnitX;
        public float Reach;
        public float Distance;
        public float Curl;
        public float Pool;
        public float EyeOpen;

        public readonly Vector2[] SegmentStarts = new Vector2[MaxSegments];
        public readonly Vector2[] SegmentEnds = new Vector2[MaxSegments];
        public readonly float[] RadiusStarts = new float[MaxSegments];
        public readonly float[] RadiusEnds = new float[MaxSegments];
        public int Count;
        public Vector2 BoundsMin;
        public Vector2 BoundsMax;
    }

    public enum ShadowHandState : byte
    {
        Emerge,
        Reach,
        Lunge,
        Hold,
        Retract,
        Sink,
    }

    private sealed class AffectedLight(EntityUid uid, float radius)
    {
        public readonly EntityUid Uid = uid;
        public readonly float Radius = radius;
        public float? SetRadius;
    }
}
