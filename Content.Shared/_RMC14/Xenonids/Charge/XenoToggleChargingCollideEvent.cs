namespace Content.Shared._RMC14.Xenonids.Charge;

[ByRefEvent]
public record struct XenoToggleChargingCollideEvent(Entity<ActiveXenoToggleChargingComponent> Charger, int ImpactStage, bool Handled = false);
