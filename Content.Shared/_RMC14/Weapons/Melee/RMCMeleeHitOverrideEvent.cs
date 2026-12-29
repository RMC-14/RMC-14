namespace Content.Shared._RMC14.Weapons.Melee;

[ByRefEvent]
public record struct RMCMeleeHitOverrideEvent(EntityUid User, bool Handled = false);
