using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Stab;

[ByRefEvent]
public record struct RMCGetTailStabEffectEvent(EntityUid Target, EntProtoId Effect, EntProtoId Tail);
