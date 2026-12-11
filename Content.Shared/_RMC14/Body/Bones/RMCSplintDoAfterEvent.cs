using Content.Shared._RMC14.Body.Zones;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Body.Bones;

/// <summary>
///     putting a splint on,
///     the limb is picked when it starts so changing where you aim halfway doesnt move it
/// </summary>
[Serializable, NetSerializable]
public sealed partial class RMCSplintDoAfterEvent : DoAfterEvent
{
    [DataField]
    public RMCTargetZone Zone;

    private RMCSplintDoAfterEvent()
    {
    }

    public RMCSplintDoAfterEvent(RMCTargetZone zone)
    {
        Zone = zone;
    }

    public override DoAfterEvent Clone()
    {
        return new RMCSplintDoAfterEvent(Zone);
    }
}
