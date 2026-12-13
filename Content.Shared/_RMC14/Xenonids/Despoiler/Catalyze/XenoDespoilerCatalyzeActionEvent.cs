using Content.Shared.Actions;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Catalyze;

public sealed partial class XenoDespoilerCatalyzeActionEvent : InstantActionEvent
{
    [DataField]
    public int HypertensionCost = 1;

    [DataField]
    public TimeSpan BuffDuration = TimeSpan.FromSeconds(10);
}
