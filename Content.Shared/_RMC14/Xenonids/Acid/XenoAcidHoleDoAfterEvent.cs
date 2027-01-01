using Content.Shared.DoAfter;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Xenonids.Acid;

[Serializable, NetSerializable]
public sealed partial class XenoAcidHoleCrawlDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class XenoAcidHoleRepairDoAfterEvent : DoAfterEvent
{
    [DataField]
    public int SheetsLeft;

    private XenoAcidHoleRepairDoAfterEvent()
    {
    }

    public XenoAcidHoleRepairDoAfterEvent(int sheetsLeft)
    {
        SheetsLeft = sheetsLeft;
    }

    public override DoAfterEvent Clone() => this;
}

[Serializable, NetSerializable]
public sealed partial class XenoAcidHoleBreakDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class XenoAcidHoleThrowDoAfterEvent : SimpleDoAfterEvent;
