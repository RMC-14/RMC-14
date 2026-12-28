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

            var remaining = Math.Max(0, (circle.RotationEnd - time).TotalSeconds);
            var rotation = (float) (-circle.RotationSpeed.Theta * remaining);
            XenoOverlayDrawing.DrawDashedCircle(args.WorldHandle, position, circle.Radius, circle.Color, rotation: rotation);
        }
    }
}
