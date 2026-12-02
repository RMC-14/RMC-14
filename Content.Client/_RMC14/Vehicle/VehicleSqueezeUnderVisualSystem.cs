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

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        EntityUid? vehicle = TryComp(_player.LocalEntity, out VehicleSqueezingUnderComponent? squeezing)
            ? squeezing.Vehicle
            : null;

        if (vehicle == _fadedVehicle)
            return;

        RestoreVehicle();

        if (!TryComp(vehicle, out SpriteComponent? sprite))
            return;

        _fadedVehicle = vehicle;
        _fadedDrawDepth = sprite.DrawDepth;
        _fadedAlpha = sprite.Color.A;
        _sprite.SetDrawDepth((vehicle.Value, sprite), (int) RmcDrawDepth.BelowMobs);
        _sprite.SetColor((vehicle.Value, sprite), sprite.Color.WithAlpha(UnderVehicleAlpha));
    }

    private void RestoreVehicle()
    {
        if (TryComp(_fadedVehicle, out SpriteComponent? sprite))
        {
            _sprite.SetDrawDepth((_fadedVehicle.Value, sprite), _fadedDrawDepth);
            _sprite.SetColor((_fadedVehicle.Value, sprite), sprite.Color.WithAlpha(_fadedAlpha));
        }

        _fadedVehicle = null;
    }
}
