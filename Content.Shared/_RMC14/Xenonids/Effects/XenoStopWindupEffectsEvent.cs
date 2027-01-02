using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Effects;

[Serializable, NetSerializable]
public sealed class XenoStopWindupEffectsEvent(NetEntity user, GameTick windupTick) : EntityEventArgs
{
    public readonly NetEntity User = user;
    public readonly GameTick WindupTick = windupTick;
}
