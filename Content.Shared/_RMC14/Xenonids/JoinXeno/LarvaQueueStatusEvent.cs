using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Xenonids.JoinXeno;

[Serializable, NetSerializable]
public sealed class LarvaQueueStatusEvent(int queueLength, int availableXenos) : EntityEventArgs
{
    public int QueueLength { get; } = queueLength;
    public int AvailableXenos { get; } = availableXenos;
}
