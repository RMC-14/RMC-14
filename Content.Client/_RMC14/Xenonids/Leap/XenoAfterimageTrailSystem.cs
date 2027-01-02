using Content.Shared._RMC14.Xenonids.Empower;
using Content.Shared._RMC14.Xenonids.Leap;
using Content.Shared.Coordinates.Helpers;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Shared.Animations;
using Robust.Shared.Spawners;

namespace Content.Client._RMC14.Xenonids.Leap;

public sealed partial class XenoAfterimageTrailSystem : EntitySystem
{
    [Dependency] private AnimationPlayerSystem _animation = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private const string FadeAnimationKey = "rmc-xeno-afterimage-fade";

    public override void FrameUpdate(float frameTime)
    {
        var leaping = EntityQueryEnumerator<XenoLeapingComponent, XenoSuperEmpoweredComponent, XenoEmpowerComponent, SpriteComponent>();
        while (leaping.MoveNext(out var uid, out _, out _, out var empower, out var sprite))
        {
            var position = _transform.GetMoverCoordinates(uid);
            var tile = position.SnapToGrid(EntityManager);
            if (!EnsureComp<XenoAfterimageTrailComponent>(uid, out var trail))
            {
                trail.LastTile = tile;
                trail.LastPosition = position;
                continue;
            }

            if (trail.LastTile == tile)
                continue;

            SpawnAfterimage((uid, trail, sprite), empower);
            trail.LastTile = tile;
            trail.LastPosition = position;
        }

        var trails = EntityQueryEnumerator<XenoAfterimageTrailComponent>();
        while (trails.MoveNext(out var uid, out _))
        {
            if (!HasComp<XenoLeapingComponent>(uid))
                RemCompDeferred<XenoAfterimageTrailComponent>(uid);
        }
    }

    private void SpawnAfterimage(Entity<XenoAfterimageTrailComponent, SpriteComponent> xeno, XenoEmpowerComponent empower)
    {
        var image = Spawn(empower.Afterimage, xeno.Comp1.LastPosition);
        if (!TryComp(image, out SpriteComponent? imageSprite))
            return;

        if (TryComp(image, out TimedDespawnComponent? despawn))
            despawn.Lifetime = (float) empower.AfterimageFadeTime.TotalSeconds;

        _sprite.CopySprite((xeno, xeno.Comp2), (image, imageSprite));
        _sprite.ClearPostShaders((image, imageSprite));
        _transform.SetWorldRotation(image, _transform.GetWorldRotation(xeno));

        var color = imageSprite.Color.WithAlpha(imageSprite.Color.A * empower.AfterimageAlpha);
        _sprite.SetColor((image, imageSprite), color);

        var fade = new Animation
        {
            Length = empower.AfterimageFadeTime,
            AnimationTracks =
            {
                new AnimationTrackComponentProperty
                {
                    ComponentType = typeof(SpriteComponent),
                    Property = nameof(SpriteComponent.Color),
                    InterpolationMode = AnimationInterpolationMode.Linear,
                    KeyFrames =
                    {
                        new AnimationTrackProperty.KeyFrame(color, 0f),
                        new AnimationTrackProperty.KeyFrame(color.WithAlpha(0f), (float) empower.AfterimageFadeTime.TotalSeconds),
                    },
                },
            },
        };

        _animation.Play(image, fade, FadeAnimationKey);
    }
}
