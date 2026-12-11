using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Evolution;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(XenoEvolutionSystem))]
public sealed partial class XenoHiveRaffleComponent : Component
{
    [DataField, AutoNetworkedField]
    public Dictionary<int, bool> RaffleTiers = new()
    {
        [2] = false,
        [3] = true,
    };

    [DataField, AutoNetworkedField]
    public HashSet<int> PhaseAClosedTiers = new();

    [DataField, AutoNetworkedField]
    public Dictionary<int, List<EntProtoId>> LeapfrogTargets = new()
    {
        [3] = new() { "CMXenoRavager", "CMXenoPraetorian", "RMCXenoCrusher", "RMCXenoBoiler", "RMCXenoDespoiler" },
    };

    [DataField]
    public int PrioritySlotTier = 3;

    [DataField]
    public float PrioritySlotFraction = 0.4f;

    [DataField, AutoNetworkedField]
    public Dictionary<EntProtoId, int> PrioritySlots = new();

    [DataField, AutoNetworkedField]
    public int PrioritySlotCap;

    [ViewVariables]
    public Dictionary<int, XenoRaffleTierInfo> LastSentTiers = new();
}
