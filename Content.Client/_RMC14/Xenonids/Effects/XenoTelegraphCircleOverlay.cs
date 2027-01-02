using Content.Shared._RMC14.Xenonids.Effects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Timing;

namespace Content.Client._RMC14.Xenonids.Effects;

public sealed class XenoTelegraphCircleOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    private readonly IEntityManager _ents;
    private readonly IGameTiming _timing;
    private readonly SharedTransformSystem _transform;

    public XenoTelegraphCircleOverlay(IEntityManager ents, IGameTiming timing)
    {
        _ents = ents;
        _timing = timing;
        _transform = ents.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var time = _timing.CurTime;
        var query = _ents.EntityQueryEnumerator<XenoTelegraphCircleComponent, TransformComponent>();
        while (query.MoveNext(out _, out var circle, out var xform))
        {
            if (xform.MapID != args.MapId || circle.Radius <= 0f)
                continue;

            var position = _transform.GetWorldPosition(xform);
            if (!args.WorldAABB.Enlarged(circle.Radius).Contains(position))
                continue;

            var remaining = (float) Math.Max(0, (circle.RotationEnd - time).TotalSeconds);
            var duration = (float) circle.RotationDuration.TotalSeconds;
            var left = duration > 0f ? Math.Min(1f, remaining / duration) : 0f;

            var startSpeed = (float) circle.RotationSpeed.Theta;
            var endSpeed = (float) circle.RotationEndSpeed.Theta;
            // integral of speed over time left, so the spin eases from start - end
            var rotation = -remaining * MathHelper.Lerp(endSpeed, startSpeed, left / 2f);

            var color = circle.Color;
            color = color.WithAlpha(MathHelper.Lerp(color.A, circle.StartAlpha, left));
            XenoOverlayDrawing.DrawDashedCircle(args.WorldHandle, position, circle.Radius, color, circle.Thickness, rotation);
        }
    }
}
