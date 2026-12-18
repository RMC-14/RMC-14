using System.Numerics;
using Content.Shared._RMC14.ParaDrop;
using Content.Shared._RMC14.Sprite;
using Robust.Client.Animations;
using Robust.Client.ComponentTrees;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Animations;
using Robust.Shared.Map;
using Robust.Shared.Spawners;

namespace Content.Client._RMC14.ParaDrop;

public sealed partial class ParaDropSystem : SharedParaDropSystem
{
    [Dependency] private AnimationPlayerSystem _animPlayer = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SpriteTreeSystem _spriteTree = default!;
    [Dependency] private TransformSystem _transform = default!;

    private const string DroppingAnimationKey = "dropping-animation";
    private const string SkyFallingAnimationKey = "sky-falling-animation";

    private readonly List<Entity<ParaDroppableComponent, ParaDroppingComponent>> _pendingFallAnimations = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(AnimationPlayerSystem));

        SubscribeLocalEvent<SkyFallingComponent, AfterAutoHandleStateEvent>(OnSkyFallingState);
        SubscribeLocalEvent<SkyFallingComponent, ComponentRemove>(OnComponentRemove);

        SubscribeLocalEvent<ParaDroppingComponent, ComponentRemove>(OnParaDroppingRemove);
    }

    private void OnSkyFallingState(Entity<SkyFallingComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (ent.Comp.OriginalScale != null || ent.Comp.RemainingTime <= 0 ||
            !TryComp<SpriteComponent>(ent, out var sprite) ||
            TerminatingOrDeleted(ent))
        {
            return;
        }

        ent.Comp.OriginalScale = sprite.Scale;
        ent.Comp.OriginalSpriteOffset = sprite.Offset;

        var fallOffset = GetFallOffset(ent, sprite, -1f);
        var animation = GetFallingDisappearingAnimation(ent.Comp.RemainingTime, sprite.Scale, ent.Comp.AnimationScale, sprite.Offset, fallOffset);
        _animPlayer.Play(ent.Owner, animation, SkyFallingAnimationKey);
    }

    private void OnComponentRemove(Entity<SkyFallingComponent> ent, ref ComponentRemove args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        _animPlayer.Stop(ent.Owner, SkyFallingAnimationKey);
        if (ent.Comp.OriginalScale is not { } scale || !TryComp<SpriteComponent>(ent, out var sprite))
            return;

        var spriteEnt = (ent.Owner, sprite);
        _sprite.SetScale(spriteEnt, scale);
        _sprite.SetOffset(spriteEnt, ent.Comp.OriginalSpriteOffset);
        _spriteTree.QueueTreeUpdate(spriteEnt);
    }

    private void OnParaDroppingRemove(Entity<ParaDroppingComponent> ent, ref ComponentRemove args)
    {
        StopFallAnimation(ent.Owner, DroppingAnimationKey, ent.Comp.OriginalSpriteOffset);
    }

    public Animation ReturnFallAnimation(float fallDuration, Vector2 fallOffset, Vector2 offset = new ())
    {
        return new Animation
        {
            Length = TimeSpan.FromSeconds(fallDuration),
            AnimationTracks =
            {
                new AnimationTrackComponentProperty()
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Offset),
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(fallOffset + offset, 0f),
                        new AnimationTrackProperty.KeyFrame(new Vector2(0f, 0) + offset, fallDuration),
                    },
                },
            },
        };
    }

    private Animation GetFallingDisappearingAnimation(float duration, Vector2 originalScale, Vector2 endScale, Vector2 originalOffset, Vector2 fallOffset)
    {
        return new Animation
        {
            Length = TimeSpan.FromSeconds(duration),
            AnimationTracks =
            {
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Scale),
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(originalScale, 0.0f),
                        new AnimationTrackProperty.KeyFrame(endScale, duration),
                    },
                    InterpolationMode = AnimationInterpolationMode.Cubic
                },
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Offset),
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(originalOffset, 0f),
                        new AnimationTrackProperty.KeyFrame(originalOffset + fallOffset, duration),
                    },
                },
            }
        };
    }

    private void SpawnParachute(float fallDuration, EntityCoordinates coordinates, ParaDroppableComponent paraDroppable, float multiplier, Vector2 offset = new())
    {
        var animationEnt = SpawnAttachedTo(paraDroppable.ParachutePrototype, coordinates);
        if (TryComp(animationEnt, out SpriteComponent? sprite))
            _sprite.SetScale((animationEnt, sprite), sprite.Scale * paraDroppable.ParachuteScale);

        var despawn = EnsureComp<TimedDespawnComponent>(animationEnt);
        despawn.Lifetime = fallDuration;

        AddComp<RMCUpdateClientLocationComponent>(animationEnt);
        var paraDropping = EnsureComp<ParaDroppingComponent>(animationEnt);
        paraDropping.RemainingTime = fallDuration;

        var fallOffset = new Vector2(0f, paraDroppable.FallHeight * multiplier);
        _animPlayer.Play(animationEnt, ReturnFallAnimation(fallDuration, fallOffset, offset), DroppingAnimationKey);
    }

    public void PlayFallAnimation(EntityUid fallingUid, float fallDuration, float timeRemaining, float fallHeight, string animationKey, out Vector2? originalSpriteOffset, ParaDroppableComponent? paraDroppable = null)
    {
        originalSpriteOffset = null;
        var multiplier = timeRemaining / fallDuration;
        var adjustedDuration = fallDuration * multiplier;
        var adjustedHeight = fallHeight * multiplier;

        if (timeRemaining > 0 && multiplier is > 0 and < 1)
        {
            var offset = new Vector2();
            var fallOffset = new Vector2(0f, adjustedHeight);
            if (TryComp(fallingUid, out SpriteComponent? sprite))
            {
                offset = sprite.Offset;
                originalSpriteOffset = offset;
                fallOffset = GetFallOffset(fallingUid, sprite, adjustedHeight);
            }

            _animPlayer.Play(fallingUid, ReturnFallAnimation(adjustedDuration, fallOffset, offset), animationKey);
            if (paraDroppable != null)
                SpawnParachute(adjustedDuration, _transform.GetMoverCoordinates(fallingUid), paraDroppable, multiplier, offset);
        }
    }

    public void StopFallAnimation(EntityUid uid, string animationKey, Vector2? originalSpriteOffset)
    {
        if (TerminatingOrDeleted(uid))
            return;

        _animPlayer.Stop(uid, animationKey);
        if (originalSpriteOffset is not { } offset || !TryComp<SpriteComponent>(uid, out var sprite))
            return;

        var spriteEnt = (uid, sprite);
        _sprite.SetOffset(spriteEnt, offset);
        _spriteTree.QueueTreeUpdate(spriteEnt);
    }

    private Vector2 GetFallOffset(EntityUid uid, SpriteComponent sprite, float height)
    {
        var offset = new Vector2(0f, height);
        if (sprite.NoRotation)
            return offset;

        var rotation = _transform.GetWorldRotation(uid) + _eye.CurrentEye.Rotation;
        if (sprite.SnapCardinals)
            rotation -= rotation.RoundToCardinalAngle();

        return (-rotation).RotateVec(offset);
    }

    public override void FrameUpdate(float frameTime)
    {
        var skyFallingQuery = EntityQueryEnumerator<SkyFallingComponent, SpriteComponent>();
        while (skyFallingQuery.MoveNext(out var uid, out var skyFalling, out var sprite))
        {
            if (sprite.NoRotation || skyFalling.OriginalScale == null)
                continue;

            var height = -(sprite.Offset - skyFalling.OriginalSpriteOffset).Length();
            var offset = GetFallOffset(uid, sprite, height);
            _sprite.SetOffset((uid, sprite), skyFalling.OriginalSpriteOffset + offset);
        }

        var paraDroppingQuery = EntityQueryEnumerator<ParaDroppableComponent, ParaDroppingComponent, SpriteComponent>();
        while (paraDroppingQuery.MoveNext(out var uid, out _, out var paraDropping, out var sprite))
        {
            if (sprite.NoRotation || paraDropping.OriginalSpriteOffset is not { } originalOffset || HasComp<SkyFallingComponent>(uid))
                continue;

            var height = (sprite.Offset - originalOffset).Length();
            var offset = GetFallOffset(uid, sprite, height);
            _sprite.SetOffset((uid, sprite), originalOffset + offset);
        }
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        _pendingFallAnimations.Clear();
        var query = EntityQueryEnumerator<ParaDroppingComponent, ParaDroppableComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var paraDropping, out var paraDroppable, out var xform))
        {
            if (xform.MapID == MapId.Nullspace || HasComp<SkyFallingComponent>(uid))
                continue;

            if (paraDropping.OriginalSpriteOffset == null && paraDroppable.LastParaDrop != null &&
                !_animPlayer.HasRunningAnimation(uid, DroppingAnimationKey))
            {
                _pendingFallAnimations.Add((uid, paraDroppable, paraDropping));
            }

            if (TryComp(uid, out SpriteComponent? sprite))
                _spriteTree.QueueTreeUpdate((uid, sprite), xform);
        }

        // Starting a fall adds ParaDroppingComponent to the new parachute.
        foreach (var (uid, paraDroppable, paraDropping) in _pendingFallAnimations)
        {
            PlayFallAnimation(uid, paraDroppable.DropDuration, paraDropping.RemainingTime, paraDroppable.FallHeight, DroppingAnimationKey, out paraDropping.OriginalSpriteOffset, paraDroppable);
        }
    }
}
