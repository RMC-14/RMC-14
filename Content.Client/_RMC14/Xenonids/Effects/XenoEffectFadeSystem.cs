using Content.Shared._RMC14.Xenonids.Effects;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._RMC14.Xenonids.Effects;

public sealed partial class XenoEffectFadeSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<XenoEffectFadeComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var fade, out var sprite))
        {
            var alpha = 1f;
            if (time < fade.StartTime)
                alpha = 0f;
            else if (fade.FadeTime > TimeSpan.Zero)
                alpha = (float) Math.Clamp((fade.EndTime - time) / fade.FadeTime, 0, 1);

            _sprite.SetColor((uid, sprite), sprite.Color.WithAlpha(alpha));
        }
    }
}
