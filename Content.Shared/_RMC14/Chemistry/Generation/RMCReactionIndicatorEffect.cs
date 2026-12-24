using Content.Shared.Chemistry.Reaction;
using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Chemistry.Generation;

public abstract partial class RMCReactionIndicatorEffect<T> : EventEntityEffect<T> where T : RMCReactionIndicatorEffect<T>
{
    [DataField]
    public ProtoId<ReactionPrototype>? Reaction;

    protected override string? ReagentEffectGuidebookText(IPrototypeManager prototype, IEntitySystemManager entSys)
    {
        return null;
    }
}
