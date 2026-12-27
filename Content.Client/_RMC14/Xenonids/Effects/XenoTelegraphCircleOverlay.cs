using Content.Shared._RMC14.Xenonids.Effects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;

namespace Content.Client._RMC14.Xenonids.Effects;

public sealed class XenoTelegraphCircleOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    private readonly IEntityManager _ents;
    private readonly SharedTransformSystem _transform;

    public XenoTelegraphCircleOverlay(IEntityManager ents)
    {
        _ents = ents;
        _transform = ents.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var query = _ents.EntityQueryEnumerator<XenoTelegraphCircleComponent, TransformComponent>();
        while (query.MoveNext(out _, out var circle, out var xform))
        {
            if (xform.MapID != args.MapId || circle.Radius <= 0f)
                continue;

            var position = _transform.GetWorldPosition(xform);
            if (!args.WorldAABB.Enlarged(circle.Radius).Contains(position))
                continue;

            XenoOverlayDrawing.DrawDashedCircle(args.WorldHandle, position, circle.Radius, circle.Color);
        }
    }
}
