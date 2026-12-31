using Content.Shared._RMC14.Xenonids.Effects;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._RMC14.Xenonids.Effects;

public sealed class XenoTelegraphTailOverlay : Overlay
{
    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    private readonly IEntityManager _ents;
    private readonly IPrototypeManager _prototypes;
    private readonly IGameTiming _timing;
    private readonly SpriteSystem _sprite;
    private readonly SharedTransformSystem _transform;
    private readonly XenoEffectFadeSystem _fade;

    public XenoTelegraphTailOverlay(IEntityManager ents, IPrototypeManager prototypes, IGameTiming timing)
    {
        _ents = ents;
        _prototypes = prototypes;
        _timing = timing;
        _sprite = ents.System<SpriteSystem>();
        _transform = ents.System<SharedTransformSystem>();
        _fade = ents.System<XenoEffectFadeSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var time = _timing.CurTime;
        var query = _ents.EntityQueryEnumerator<XenoTelegraphTailComponent, XenoEffectFadeComponent, TransformComponent>();
        while (query.MoveNext(out _, out var tail, out var fade, out var xform))
        {
            if (xform.MapID != args.MapId || tail.Length <= 0f)
                continue;

            var (position, rotation) = _transform.GetWorldPositionRotation(xform);
            if (!args.WorldAABB.Enlarged(tail.Length).Contains(position))
                continue;

            var extended = tail.ExtendTime > TimeSpan.Zero
                ? (float) Math.Clamp((time - fade.StartTime) / tail.ExtendTime, 0, 1)
                : 1f;

            var segment = _sprite.GetState(tail.Segment).GetFrame(RsiDirection.South, 0);
            var tip = _sprite.GetState(tail.Tip).GetFrame(RsiDirection.South, 0);
            var color = (tail.Tint ?? Color.White).WithAlpha(_fade.GetAlpha(fade));
            if (tail.Tint != null)
                args.WorldHandle.UseShader(_prototypes.Index<ShaderPrototype>(XenoOverlayDrawing.GreyscaleShader).Instance());

            XenoOverlayDrawing.DrawTail(args.WorldHandle, position, rotation, tail.Length, segment, tip, color, extended);
            args.WorldHandle.UseShader(null);
        }
    }
}
