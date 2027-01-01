using Content.Client._RMC14.Sprite;
using Content.Client._RMC14.Xenonids;
using Content.Shared._RMC14.Buckle;
using Content.Shared._RMC14.Sprite;
using Content.Shared.Buckle.Components;
using Robust.Client.GameObjects;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._RMC14.Buckle;

public sealed partial class RMCBuckleVisualsSystem : EntitySystem
{
    [Dependency] private RMCSpriteSystem _rmcSprite = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    private const string StrapLayer = "rmc-strap-overlay";

    public override void Initialize()
    {
        SubscribeLocalEvent<BuckleComponent, AfterAutoHandleStateEvent>(OnBuckleState);
        SubscribeLocalEvent<StrapComponent, AfterAutoHandleStateEvent>(OnStrapState);

        SubscribeLocalEvent<RMCStrapOverlayComponent, StrappedEvent>(OnStrapped);
        SubscribeLocalEvent<RMCStrapOverlayComponent, UnstrappedEvent>(OnUnstrapped);

        SubscribeLocalEvent<RMCBuckleDrawDepthComponent, GetDrawDepthEvent>(OnGetDrawDepth, after: [typeof(XenoVisualizerSystem)]);
        SubscribeLocalEvent<RMCStrapDrawDepthComponent, GetDrawDepthEvent>(OnGetDrawDepth, after: [typeof(XenoVisualizerSystem)]);
    }

    private void OnBuckleState(Entity<BuckleComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        _rmcSprite.UpdateDrawDepth(ent.Owner);
        UpdateStrapOverlay(ent);
    }

    private void OnStrapState(Entity<StrapComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!HasComp<RMCStrapDrawDepthComponent>(ent))
            return;

        _rmcSprite.UpdateDrawDepth(ent.Owner);
    }

    private void OnStrapped(Entity<RMCStrapOverlayComponent> ent, ref StrappedEvent args)
    {
        UpdateStrapOverlay(args.Buckle);
    }

    private void OnUnstrapped(Entity<RMCStrapOverlayComponent> ent, ref UnstrappedEvent args)
    {
        UpdateStrapOverlay(args.Buckle);
    }

    private void OnGetDrawDepth(Entity<RMCBuckleDrawDepthComponent> ent, ref GetDrawDepthEvent args)
    {
        if (TryComp(ent, out BuckleComponent? buckle) &&
            TryComp(buckle.BuckledTo, out StrapComponent? strap) &&
            GetDrawDepth((ent, buckle), (buckle.BuckledTo.Value, strap)) is { } drawDepth)
        {
            args.DrawDepth = (DrawDepth) drawDepth;
        }
    }

    private void OnGetDrawDepth(Entity<RMCStrapDrawDepthComponent> ent, ref GetDrawDepthEvent args)
    {
        if (TryComp(ent, out StrapComponent? strap) && strap.BuckledEntities.Count > 0)
            args.DrawDepth = ent.Comp.StrappedDepth;
        else
            args.DrawDepth = ent.Comp.UnstrappedDepth;
    }

    private void UpdateStrapOverlay(Entity<BuckleComponent> buckle)
    {
        if (!TryComp(buckle.Comp.BuckledTo, out RMCStrapOverlayComponent? overlay))
        {
            _sprite.RemoveLayer(buckle.Owner, StrapLayer, logMissing: false);
            return;
        }

        if (!TryComp(buckle, out SpriteComponent? sprite))
            return;

        var layer = _sprite.LayerMapReserve((buckle.Owner, sprite), StrapLayer);
        _sprite.LayerSetSprite((buckle.Owner, sprite), layer, overlay.Sprite);
    }

    private int? GetDrawDepth(Entity<BuckleComponent> buckle, Entity<StrapComponent> strap)
    {
        var buckleDepth = (int?) CompOrNull<RMCBuckleDrawDepthComponent>(buckle)?.BuckleDepth;

        if (!TryComp(strap, out SpriteComponent? strapSprite))
            return null;

        if (HasComp<RMCStrapNoDrawDepthChangeComponent>(strap) &&
            buckleDepth == null)
        {
            buckleDepth = strapSprite.DrawDepth + 1;
        }

        if (buckleDepth == null)
        {
            var isNorth = Transform(strap).LocalRotation.GetCardinalDir() == Direction.North;
            if (isNorth)
                buckleDepth = strapSprite.DrawDepth - 1;
            else
                buckleDepth = strapSprite.DrawDepth + 1;
        }

        return buckleDepth;
    }
}
