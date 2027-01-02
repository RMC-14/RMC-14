using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.Effects;

[Serializable, NetSerializable]
public sealed class XenoEffectsEvent(NetEntity user, List<XenoEffect> effects, GameTick? windupTick, bool confirm = false) : EntityEventArgs
{
    public readonly NetEntity User = user;
    public readonly List<XenoEffect> Effects = effects;
    public readonly GameTick? WindupTick = windupTick;
    public readonly bool Confirm = confirm;
}

[Serializable, NetSerializable]
public readonly record struct XenoEffect(
    EntProtoId Id,
    NetCoordinates Coordinates,
    Angle Rotation = default,
    float Radius = 0f,
    TimeSpan Duration = default,
    float Length = 0f);
