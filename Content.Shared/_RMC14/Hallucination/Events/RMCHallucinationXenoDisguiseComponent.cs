using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationXenoDisguiseComponent : Component
{
    [DataField]
    public TimeSpan Duration = TimeSpan.FromMinutes(1);

    [DataField]
    public List<EntProtoId> Xenos = new()
    {
        "RMCHallucinationRunner",
        "RMCHallucinationDrone",
        "RMCHallucinationLurker",
    };
}
