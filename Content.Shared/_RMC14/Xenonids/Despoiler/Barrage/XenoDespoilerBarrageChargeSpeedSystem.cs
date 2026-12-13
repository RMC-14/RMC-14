using Content.Shared.Movement.Systems;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Barrage;

public sealed partial class XenoDespoilerBarrageChargeSpeedSystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _speed = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<XenoDespoilerChargingBarrageComponent, RefreshMovementSpeedModifiersEvent>(OnRefresh);
        SubscribeLocalEvent<XenoDespoilerChargingBarrageComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<XenoDespoilerChargingBarrageComponent, ComponentShutdown>(OnShutdown);
    }

    private void OnStartup(EntityUid uid, XenoDespoilerChargingBarrageComponent comp, ComponentStartup args)
    {
        _speed.RefreshMovementSpeedModifiers(uid);
    }

    private void OnShutdown(EntityUid uid, XenoDespoilerChargingBarrageComponent comp, ref ComponentShutdown args)
    {
        _speed.RefreshMovementSpeedModifiers(uid);
    }

    private void OnRefresh(EntityUid uid, XenoDespoilerChargingBarrageComponent comp, RefreshMovementSpeedModifiersEvent args)
    {
        if (comp.LifeStage >= ComponentLifeStage.Stopping)
            return;

        var mult = comp.SpeedMultiplier <= 0 ? 0.5f : comp.SpeedMultiplier;
        args.ModifySpeed(mult, mult);
    }
}
