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

        var query = EntityQueryEnumerator<XenoEffectFadeComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var fade, out var sprite))
        {
            _sprite.SetColor((uid, sprite), sprite.Color.WithAlpha(GetAlpha(fade)));
        }
    }

    public float GetAlpha(XenoEffectFadeComponent fade)
    {
        var time = _timing.CurTime;
        if (time < fade.StartTime)
            return 0f;

        if (fade.FadeTime <= TimeSpan.Zero)
            return 1f;

        return (float) Math.Clamp((fade.EndTime - time) / fade.FadeTime, 0, 1);
    }
}
