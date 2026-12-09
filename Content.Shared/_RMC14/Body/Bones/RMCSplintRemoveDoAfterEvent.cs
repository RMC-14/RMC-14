using Content.Shared._RMC14.Body.Zones;
using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Body.Bones;

/// <summary>
///     taking the splint off one limb,
///     or every splint when the zone is null
/// </summary>
[Serializable, NetSerializable]
public sealed partial class RMCSplintRemoveDoAfterEvent : DoAfterEvent
{
    [DataField]
    public RMCTargetZone? Zone;

    private RMCSplintRemoveDoAfterEvent()
    {
    }

    public RMCSplintRemoveDoAfterEvent(RMCTargetZone? zone)
    {
        Zone = zone;
    }

    public override DoAfterEvent Clone()
    {
        return new RMCSplintRemoveDoAfterEvent(Zone);
    }
}
