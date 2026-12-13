using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Xenonids.Evolution;

[Serializable, NetSerializable]
public enum XenoEvolutionUIKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public sealed class XenoEvolveBuiState : BoundUserInterfaceState
{
    public readonly bool LackingOvipositor;
    public readonly Dictionary<string, int> RaffleCandidates;
    public readonly HashSet<string> RaffleGatedTargets;

    public readonly List<string> LeapfrogTargets;
    public readonly HashSet<int> OpenRaffleTiers;
    public readonly Dictionary<int, XenoRaffleTierInfo> RaffleTiers;

    public XenoEvolveBuiState(
        bool lackingOvipositor,
        Dictionary<string, int> raffleCandidates,
        HashSet<string> raffleGatedTargets,
        List<string> leapfrogTargets,
        HashSet<int> openRaffleTiers,
        Dictionary<int, XenoRaffleTierInfo> raffleTiers)
    {
        LackingOvipositor = lackingOvipositor;
        RaffleCandidates = raffleCandidates;
        RaffleGatedTargets = raffleGatedTargets;
        LeapfrogTargets = leapfrogTargets;
        OpenRaffleTiers = openRaffleTiers;
        RaffleTiers = raffleTiers;
    }
}

[Serializable, NetSerializable]
public readonly record struct XenoRaffleTierInfo(int Used, int Max, int Waiting);

[Serializable, NetSerializable]
public sealed class XenoEvolveBuiMsg(EntProtoId choice) : BoundUserInterfaceMessage
{
    public readonly EntProtoId Choice = choice;
}

[Serializable, NetSerializable]
public sealed class XenoJoinRaffleBuiMsg(EntProtoId choice) : BoundUserInterfaceMessage
{
    public readonly EntProtoId Choice = choice;
}

[Serializable, NetSerializable]
public sealed class XenoLeaveRaffleBuiMsg : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class XenoStrainBuiMsg(EntProtoId choice) : BoundUserInterfaceMessage
{
    public readonly EntProtoId Choice = choice;
}
