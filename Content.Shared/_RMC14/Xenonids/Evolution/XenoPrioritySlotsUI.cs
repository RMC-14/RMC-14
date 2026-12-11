using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Xenonids.Evolution;

[Serializable, NetSerializable]
public enum XenoPrioritySlotsUIKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class XenoPrioritySlotsBuiState(Dictionary<string, int> raffleCandidates) : BoundUserInterfaceState
{
    public readonly Dictionary<string, int> RaffleCandidates = raffleCandidates;
}

[Serializable, NetSerializable]
public sealed class XenoPrioritySlotsChangeBuiMsg(EntProtoId caste, int change) : BoundUserInterfaceMessage
{
    public readonly EntProtoId Caste = caste;
    public readonly int Change = change;
}
