using Robust.Client.Placement;
using Robust.Client.Placement.Modes;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.Client._RMC14.Weather;

public sealed class RMCFacingSnapgridCenter(PlacementManager placement) : SnapgridCenter(placement)
{
    private readonly SharedTransformSystem _transform = placement.EntityManager.System<SharedTransformSystem>();

    public override void AlignPlacementMode(ScreenCoordinates mouseScreen)
    {
        base.AlignPlacementMode(mouseScreen);

        if (pManager.CurrentPlacementOverlayEntity is { } preview)
            _transform.SetLocalRotationNoLerp(preview, pManager.Direction.ToAngle());
    }
}
