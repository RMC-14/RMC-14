using System.Linq;
using System.Numerics;
using Content.Client._RMC14.ItemPickup;
using Content.Client._RMC14.Movement;
// RMC14
using Content.Client._RMC14.Vehicle;
using Content.Client._RMC14.Weapons.Ranged;
using Content.Client._RMC14.Weapons.Ranged.Prediction;
// RMC14
using Content.Client.Animations;
using Content.Client.Gameplay;
using Content.Client.Items;
using Content.Client.Weapons.Ranged.Components;
using Content.Shared._RMC14.Weapons.Ranged;
using Content.Shared._RMC14.Weapons.Ranged.Prediction;
using Content.Shared.CCVar;
using Content.Shared.Hands.Components;
using Content.Shared.CombatMode;
// RMC14
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
// RMC14
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Input;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Shared.Animations;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using SharedGunSystem = Content.Shared.Weapons.Ranged.Systems.SharedGunSystem;
using TimedDespawnComponent = Robust.Shared.Spawners.TimedDespawnComponent;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Client.Weapons.Ranged.Systems;

public sealed partial class GunSystem : SharedGunSystem
{
    [Dependency] private readonly IEyeManager _eyeManager = default!;
    [Dependency] private readonly IInputManager _inputManager = default!;
    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly IStateManager _state = default!;
    [Dependency] private readonly AnimationPlayerSystem _animPlayer = default!;
    [Dependency] private readonly InputSystem _inputSystem = default!;
    [Dependency] private readonly IConfigurationManager _cfg = default!;
    [Dependency] private readonly SharedMapSystem _maps = default!;
    [Dependency] private readonly SharedTransformSystem _xform = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;

    // RMC14
    [Dependency] private readonly ItemPickupSystem _itemPickup = default!;
    [Dependency] private readonly GunAkimboSystem _akimbo = default!;
    [Dependency] private readonly GunPredictionSystem _gunPrediction = default!;
    [Dependency] private readonly RMCGunSystem _rmcGun = default!;
    [Dependency] private readonly RMCLagCompensationSystem _rmcLagCompensation = default!;
    [Dependency] private readonly VehicleTurretMuzzleOffsetSystem _vehicleTurretMuzzleOffset = default!;
    // RMC14

    public static readonly EntProtoId HitscanProto = "HitscanEffect";

    public bool SpreadOverlay
    {
        get => _spreadOverlay;
        set
        {
            if (_spreadOverlay == value)
                return;

            _spreadOverlay = value;
            var overlayManager = IoCManager.Resolve<IOverlayManager>();

            if (_spreadOverlay)
            {
                overlayManager.AddOverlay(new GunSpreadOverlay(
                    EntityManager,
                    _eyeManager,
                    Timing,
                    _inputManager,
                    _player,
                    this,
                    TransformSystem));
            }
            else
            {
                overlayManager.RemoveOverlay<GunSpreadOverlay>();
            }
        }
    }

    private bool _spreadOverlay;
    private bool _alternateAkimboLatched;
    private BoundKeyFunction? _alternateAkimboLatchedKey;
    private TimeSpan? _alternateAkimboLatchedUntil;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesOutsidePrediction = true;
        SubscribeLocalEvent<AmmoCounterComponent, ItemStatusCollectMessage>(OnAmmoCounterCollect);
        SubscribeLocalEvent<AmmoCounterComponent, UpdateClientAmmoEvent>(OnUpdateClientAmmo);
        SubscribeAllEvent<MuzzleFlashEvent>(OnMuzzleFlash);

        // Plays animated effects on the client.
        SubscribeNetworkEvent<HitscanEvent>(OnHitscan);

        InitializeMagazineVisuals();
        InitializeSpentAmmo();
    }

    private void OnUpdateClientAmmo(EntityUid uid, AmmoCounterComponent ammoComp, ref UpdateClientAmmoEvent args)
    {
        UpdateAmmoCount(uid, ammoComp, args.AritifialIncrease); //RMC14
    }

    private void OnMuzzleFlash(MuzzleFlashEvent args)
    {
        var gunUid = GetEntity(args.Uid);

        CreateEffect(gunUid, args, gunUid, _player.LocalEntity, args.Offset, args.OriginOffset); //RMC14
    }

    private void OnHitscan(HitscanEvent ev)
    {
        // ALL I WANT IS AN ANIMATED EFFECT

        // TODO EFFECTS
        // This is very jank
        // because the effect consists of three unrelatd entities, the hitscan beam can be split appart.
        // E.g., if a grid rotates while part of the beam is parented to the grid, and part of it is parented to the map.
        // Ideally, there should only be one entity, with one sprite that has multiple layers
        // Or at the very least, have the other entities parented to the same entity to make sure they stick together.
        foreach (var a in ev.Sprites)
        {
            if (a.Sprite is not SpriteSpecifier.Rsi rsi)
                continue;

            var coords = GetCoordinates(a.coordinates);

            if (!TryComp(coords.EntityId, out TransformComponent? relativeXform))
                continue;

            var ent = Spawn(HitscanProto, coords);
            var sprite = Comp<SpriteComponent>(ent);

            var xform = Transform(ent);
            var targetWorldRot = a.angle + _xform.GetWorldRotation(relativeXform);
            var delta = targetWorldRot - _xform.GetWorldRotation(xform);
            _xform.SetLocalRotationNoLerp(ent, xform.LocalRotation + delta, xform);

            sprite[EffectLayers.Unshaded].AutoAnimated = false;
            _sprite.LayerSetSprite((ent, sprite), EffectLayers.Unshaded, rsi);
            _sprite.LayerSetRsiState((ent, sprite), EffectLayers.Unshaded, rsi.RsiState);
            _sprite.SetScale((ent, sprite), new Vector2(a.Distance, 1f));
            sprite[EffectLayers.Unshaded].Visible = true;

            var anim = new Animation()
            {
                Length = TimeSpan.FromSeconds(0.48f),
                AnimationTracks =
                {
                    new AnimationTrackSpriteFlick()
                    {
                        LayerKey = EffectLayers.Unshaded,
                        KeyFrames =
                        {
                            new AnimationTrackSpriteFlick.KeyFrame(rsi.RsiState, 0f),
                        }
                    }
                }
            };

            _animPlayer.Play(ent, anim, "hitscan-effect");
        }
    }

    public override void Update(float frameTime)
    {
        if (!Timing.IsFirstTimePredicted)
            return;

        UpdateAlternateAkimboLatch();

        var entityNull = _player.LocalEntity;

        if (entityNull == null || !TryComp<CombatModeComponent>(entityNull, out var combat) || !combat.IsInCombatMode)
        {
            ResetAlternateAkimboLatch();
            return;
        }

        var entity = entityNull.Value;

        if (!TryGetGun(entity, out var gunUid, out var gun))
        {
            ResetAlternateAkimboLatch();
            return;
        }

        var guns = GetRequestedGuns(entity, (gunUid, gun));
        var alternateAkimbo = IsAlternateAkimbo(entity, (gunUid, gun));

        var useKey = gun.UseKey ? EngineKeyFunctions.Use : EngineKeyFunctions.UseSecondary;

        if (_inputSystem.CmdStates.GetState(useKey) != BoundKeyState.Down && !gun.BurstActivated)
        {
            if (alternateAkimbo)
                ResetAlternateAkimboLatch();

            StopRequestedGuns(guns);
            return;
        }

        if (alternateAkimbo && _alternateAkimboLatched)
            return;

        // RMC14
        if (!AnyGunReady(guns))
            return;

        var mousePos = _eyeManager.PixelToMap(_inputManager.MouseScreenPosition);

        if (mousePos.MapId == MapId.Nullspace)
        {
            StopRequestedGuns(guns);
            return;
        }

        // Define target coordinates relative to gun entity, so that network latency on moving grids doesn't fuck up the target location.
        // RMC14
        var coordinateEntity = HasComp<GunUseGunOriginComponent>(gunUid) ? gunUid : entity;
        var coordinates = TransformSystem.ToCoordinates(coordinateEntity, mousePos);
        // RMC14

        NetEntity? target = null;
        // RMC14 start
        //if (_state.CurrentState is GameplayStateBase screen)
        //    target = GetNetEntity(screen.GetClickedEntity(mousePos));
        target = GetNetEntity(_rmcGun.GetAttackTarget(entity, mousePos, (gunUid, gun)));
        // RMC14 end

        if (_player.LocalSession is not { } session)
            return;

        if (_itemPickup.RecentItemPickUp)
            return;

        Log.Debug($"Sending shoot request tick {Timing.CurTick} / {Timing.CurTime}");

        var requestedShot = false;
        foreach (var requestedGun in guns)
        {
            if (requestedGun.Comp.NextFire > Timing.CurTime)
                continue;

            if (requestedGun.Owner != gunUid && !_akimbo.CanFireOffHand(entity, requestedGun.Owner))
                continue;

            var rearmSemiAuto = ShouldRearmSemiAuto(requestedGun);
            var projectiles = _gunPrediction.ShootRequested(
                GetNetEntity(requestedGun.Owner),
                GetNetCoordinates(coordinates),
                target,
                null,
                session,
                rearmSemiAuto);

            RaisePredictiveEvent(new RequestShootEvent()
            {
                Target = target,
                Coordinates = GetNetCoordinates(coordinates),
                Gun = GetNetEntity(requestedGun.Owner),
                RearmSemiAuto = rearmSemiAuto,
                Shot = projectiles?.Select(e => e.Id).ToList(),
                LastRealTick = _rmcLagCompensation.GetLastRealTick(null),
            });

            requestedShot = true;
        }

        if (alternateAkimbo && requestedShot)
            LatchAlternateAkimbo(useKey, ShouldRearmSemiAuto((gunUid, gun)) ? gun.NextFire : null);
    }

    private bool ShouldRearmSemiAuto(Entity<GunComponent> gun)
    {
        return _cfg.GetCVar(CCVars.ControlHoldToAttackRanged) &&
               gun.Comp.SelectedMode == SelectiveFire.SemiAuto &&
               !HasComp<GunClickToFireComponent>(gun.Owner) &&
               (gun.Comp.AvailableModes & SelectiveFire.FullAuto) == 0;
    }

    private List<Entity<GunComponent>> GetRequestedGuns(EntityUid user, Entity<GunComponent> activeGun)
    {
        var guns = new List<Entity<GunComponent>> { activeGun };

        if (_akimbo.GetAkimboMode(user, activeGun.Comp) != GunAkimboMode.FireBoth ||
            !TryComp(activeGun, out GunDualWieldingComponent? dualWielding) ||
            dualWielding.WeaponGroup == GunDualWieldingGroup.None ||
            !TryComp(user, out HandsComponent? hands) ||
            !_akimbo.TryGetOtherDualWieldedGun((user, hands), (activeGun.Owner, dualWielding), out var otherGun, out _) ||
            !TryComp(otherGun, out GunComponent? otherGunComp))
        {
            return guns;
        }

        guns.Add((otherGun.Owner, otherGunComp));
        return guns;
    }

    // RMC14
    private bool AnyGunReady(List<Entity<GunComponent>> guns)
    {
        foreach (var gun in guns)
        {
            if (gun.Comp.NextFire <= Timing.CurTime)
                return true;
        }

        return false;
    }

    private void StopRequestedGuns(List<Entity<GunComponent>> guns)
    {
        foreach (var gun in guns)
        {
            if (gun.Comp.ShotCounter != 0)
                RaisePredictiveEvent(new RequestStopShootEvent { Gun = GetNetEntity(gun.Owner) });
        }
    }

    private bool IsAlternateAkimbo(EntityUid user, Entity<GunComponent> activeGun)
    {
        return _akimbo.GetAkimboMode(user, activeGun.Comp) == GunAkimboMode.AlternateHands &&
               TryComp(activeGun.Owner, out GunDualWieldingComponent? dualWielding) &&
               dualWielding.WeaponGroup != GunDualWieldingGroup.None &&
               TryComp(user, out HandsComponent? hands) &&
               _akimbo.TryGetOtherDualWieldedGun((user, hands), (activeGun.Owner, dualWielding), out _, out _);
    }

    private void UpdateAlternateAkimboLatch()
    {
        if (!_alternateAkimboLatched || _alternateAkimboLatchedKey is not { } key)
            return;

        if (_inputSystem.CmdStates.GetState(key) != BoundKeyState.Down ||
            _alternateAkimboLatchedUntil is { } until && Timing.CurTime >= until)
        {
            ResetAlternateAkimboLatch();
        }
    }

    private void LatchAlternateAkimbo(BoundKeyFunction useKey, TimeSpan? until)
    {
        _alternateAkimboLatched = true;
        _alternateAkimboLatchedKey = useKey;
        _alternateAkimboLatchedUntil = until;
    }

    private void ResetAlternateAkimboLatch()
    {
        _alternateAkimboLatched = false;
        _alternateAkimboLatchedKey = null;
        _alternateAkimboLatchedUntil = null;
    }

    protected override void Popup(string message, EntityUid? uid, EntityUid? user)
    {
        if (uid == null || user == null || !Timing.IsFirstTimePredicted)
            return;

        PopupSystem.PopupEntity(message, uid.Value, user.Value);
    }

    protected override void CreateEffect(EntityUid gunUid, MuzzleFlashEvent message, EntityUid? tracked = null, EntityUid? player = null, Vector2 offset = default, Vector2 originOffset = default)
    {
        if (!Timing.IsFirstTimePredicted)
            return;

        // EntityUid check added to stop throwing exceptions due to https://github.com/space-wizards/space-station-14/issues/28252
        // TODO: Check to see why invalid entities are firing effects.
        if (gunUid == EntityUid.Invalid)
        {
            Log.Debug($"Invalid Entity sent MuzzleFlashEvent (proto: {message.Prototype}, gun: {ToPrettyString(gunUid)})");
            return;
        }

        var gunXform = Transform(gunUid);
        var gridUid = gunXform.GridUid;
        EntityCoordinates coordinates;

        if (TryComp(gridUid, out MapGridComponent? mapGrid))
        {
            coordinates = new EntityCoordinates(gridUid.Value, _maps.LocalToGrid(gridUid.Value, mapGrid, gunXform.Coordinates));
        }
        else if (gunXform.MapUid != null)
        {
            coordinates = new EntityCoordinates(gunXform.MapUid.Value, TransformSystem.GetWorldPosition(gunXform));
        }
        else
        {
            return;
        }

        var ent = Spawn(message.Prototype, coordinates);
        TransformSystem.SetWorldRotationNoLerp(ent, message.Angle);

        // RMC14
        if (_vehicleTurretMuzzleOffset.TryGetGunPose(gunUid, null, out var origin, out var rotation))
        {
            var renderedMap = TransformSystem.ToMapCoordinates(origin);
            var effectXform = Transform(ent);
            effectXform.ActivelyLerping = false;
            var rotationOffset = (message.Angle - rotation).Reduced();
            TransformSystem.SetWorldRotationNoLerp((ent, effectXform), rotation + rotationOffset);
            TransformSystem.SetWorldPosition((ent, effectXform), renderedMap.Position + (rotation + rotationOffset).RotateVec(offset));

            var track = EnsureComp<VehicleTurretTrackedMuzzleFlashComponent>(ent);
            track.Weapon = gunUid;
            track.Offset = offset;
            track.RotationOffset = rotationOffset;
        }
        else if (tracked != null)
        {
            var track = EnsureComp<TrackUserComponent>(ent);
            track.User = tracked;
            track.Offset = offset; // RMC14
            track.OriginOffset = originOffset; // RMC14
        }

        var rmcFlashEv = new RMCMuzzleFlashCreatedEvent(ent, message.Angle);
        RaiseLocalEvent(gunUid, ref rmcFlashEv);
        // RMC14

        var lifetime = 0.4f;

        if (TryComp<TimedDespawnComponent>(gunUid, out var despawn))
        {
            lifetime = despawn.Lifetime;
        }

        var anim = new Animation()
        {
            Length = TimeSpan.FromSeconds(lifetime),
            AnimationTracks =
            {
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Color),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(Color.White.WithAlpha(1f), 0),
                        new AnimationTrackProperty.KeyFrame(Color.White.WithAlpha(0f), lifetime)
                    }
                }
            }
        };

        _animPlayer.Play(ent, anim, "muzzle-flash");
        // RMC14
        if (!TryComp(ent, out PointLightComponent? light))
        {
            light = Factory.GetComponent<PointLightComponent>();
            light.NetSyncEnabled = false;
            AddComp(ent, light);
        }

        Lights.SetEnabled(ent, true, light);
        Lights.SetRadius(ent, 2f, light);
        Lights.SetColor(ent, Color.FromHex("#cc8e2b"), light);
        Lights.SetEnergy(ent, 5f, light);
        // RMC14

        var animTwo = new Animation()
        {
            Length = TimeSpan.FromSeconds(lifetime),
            AnimationTracks =
            {
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(PointLightComponent),
                    Property = nameof(PointLightComponent.Energy),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(5f, 0),
                        new AnimationTrackProperty.KeyFrame(0f, lifetime)
                    }
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(PointLightComponent),
                    Property = nameof(PointLightComponent.AnimatedEnable),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(true, 0),
                        new AnimationTrackProperty.KeyFrame(false, lifetime)
                    }
                }
            }
        };

        // RMC14
        var uidPlayer = EnsureComp<AnimationPlayerComponent>(ent);

        _animPlayer.Stop(ent, uidPlayer, "muzzle-flash-light");
        _animPlayer.Play((ent, uidPlayer), animTwo, "muzzle-flash-light");
        // RMC14
    }

    public override void ShootProjectile(EntityUid uid,
        Vector2 direction,
        Vector2 gunVelocity,
        EntityUid? gunUid,
        EntityUid? user = null,
        float speed = 20)
    {
        EnsureComp<PredictedProjectileClientComponent>(uid);
        Physics.UpdateIsPredicted(uid);
        base.ShootProjectile(uid, direction, gunVelocity, gunUid, user, speed);
    }
}
