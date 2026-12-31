using Content.Shared._RMC14.Xenonids.Effects;
using Robust.Shared.Timing;

namespace Content.Client._RMC14.Xenonids.Effects;

public sealed partial class XenoEffectFadeSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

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
