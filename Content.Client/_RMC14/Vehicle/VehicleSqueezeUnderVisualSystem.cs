using Content.Shared._RMC14.Vehicle;
using Robust.Client.GameObjects;
using Robust.Client.Player;
using RmcDrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._RMC14.Vehicle;

public sealed class VehicleSqueezeUnderVisualSystem : EntitySystem
{
    private const float UnderVehicleAlpha = 0.5f;

    [Dependency] private readonly IPlayerManager _player = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;

    private EntityUid? _fadedVehicle;
    private int _fadedDrawDepth;
    private float _fadedAlpha;

    public override void Shutdown()
    {
        base.Shutdown();
        RestoreVehicle();
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        EntityUid? vehicle = null;
        if (_player.LocalEntity is { } local &&
            TryComp(local, out VehicleSqueezingUnderComponent? squeezing))
        {
            var squeezedUnder = squeezing.Vehicle;
            if (squeezedUnder.IsValid() && !TerminatingOrDeleted(squeezedUnder))
                vehicle = squeezedUnder;
        }

        if (vehicle == _fadedVehicle)
            return;

        RestoreVehicle();

        if (vehicle is not { } newVehicle || !TryComp(newVehicle, out SpriteComponent? sprite))
            return;

        _fadedVehicle = newVehicle;
        _fadedDrawDepth = sprite.DrawDepth;
        _fadedAlpha = sprite.Color.A;
        _sprite.SetDrawDepth((newVehicle, sprite), (int) RmcDrawDepth.BelowMobs);
        _sprite.SetColor((newVehicle, sprite), sprite.Color.WithAlpha(UnderVehicleAlpha));
    }

    private void RestoreVehicle()
    {
        if (_fadedVehicle is not { } vehicle)
            return;

        _fadedVehicle = null;
        if (TerminatingOrDeleted(vehicle) || !TryComp(vehicle, out SpriteComponent? sprite))
            return;

        _sprite.SetDrawDepth((vehicle, sprite), _fadedDrawDepth);
        _sprite.SetColor((vehicle, sprite), sprite.Color.WithAlpha(_fadedAlpha));
    }
}
