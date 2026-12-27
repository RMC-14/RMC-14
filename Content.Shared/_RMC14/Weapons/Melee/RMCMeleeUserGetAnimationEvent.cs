using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Weapons.Melee;

[ByRefEvent]
public record struct RMCMeleeUserGetAnimationEvent(EntityUid? Target, EntProtoId Animation);
