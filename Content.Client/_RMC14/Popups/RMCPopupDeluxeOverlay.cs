using System.Numerics;
using Content.Shared.Examine;
using Robust.Client.Graphics;
using Robust.Shared.Enums;

namespace Content.Client._RMC14.Popups;

public sealed partial class RMCPopupDeluxeOverlay : Overlay
{
    [Dependency] private IEntityManager _entity = default!;

    private readonly RMCPopupDeluxeControl _control;
    private readonly ExamineSystemShared _examine;
    private readonly SharedTransformSystem _transform;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public RMCPopupDeluxeOverlay(RMCPopupDeluxeControl control)
    {
        IoCManager.InjectDependencies(this);
        _control = control;
        _examine = _entity.System<ExamineSystemShared>();
        _transform = _entity.System<SharedTransformSystem>();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _control.Visible;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.ViewportControl == null || args.Viewport.Eye is not { } eye)
            return;

        var matrix = args.ViewportControl.GetWorldToScreenMatrix();
        var query = _entity.AllEntityQueryEnumerator<RMCPopupDeluxeComponent, TransformComponent>();
        while (query.MoveNext(out var comp, out var xform))
        {
            var position = _transform.GetMapCoordinates(xform);
            if (position.MapId != args.MapId || !args.WorldBounds.Contains(position.Position))
                continue;

            // so you cant see where somebody is through walls
            var distance = (position.Position - eye.Position.Position).Length();
            if (!_examine.InRangeUnOccluded(eye.Position, position, distance, null))
                continue;

            _control.DrawLines(args.ScreenHandle, comp.Stream, Vector2.Transform(position.Position, matrix));
        }
    }
}
