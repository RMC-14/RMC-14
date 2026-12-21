namespace Content.Shared._RMC14.Damage;

[ByRefEvent]
public record struct DamageStateNonDeadAttemptEvent(bool Cancelled = false);
