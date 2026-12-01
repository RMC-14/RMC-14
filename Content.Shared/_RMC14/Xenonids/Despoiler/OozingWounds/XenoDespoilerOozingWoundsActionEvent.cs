using Content.Shared._RMC14.Xenonids.Despoiler.Lingering;
using Content.Shared._RMC14.Xenonids.Despoiler.Spray;
using Content.Shared.Actions;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.Shared._RMC14.Xenonids.Despoiler.OozingWounds;

public sealed partial class XenoDespoilerOozingWoundsActionEvent : InstantActionEvent
{
    [DataField]
    public int BaseRadius = 1;

    [DataField]
    public float FirstSeverityHpThreshold = 0.7f;

    [DataField]
    public float SecondSeverityHpThreshold = 0.3f;

    [DataField]
    public float LingeringAcidChance = 0.2f;

    [DataField]
    public TimeSpan DistanceDelayPerTile = TimeSpan.FromSeconds(0.2);

    [DataField]
    public EntProtoId<TimedDespawnComponent> TelegraphProto = "RMCEffectDespoilerOozingTelegraph";

    [DataField]
    public EntProtoId<XenoDespoilerAcidSprayComponent> AcidSprayProto = "RMCEffectDespoilerAcidSpray";

    [DataField]
    public EntProtoId<XenoDespoilerAcidSprayComponent> AcidSprayEmpoweredProto = "RMCEffectDespoilerAcidSprayEmpowered";

    [DataField]
    public EntProtoId<XenoDespoilerLingeringAcidComponent> LingeringAcidProto = "RMCEffectDespoilerLingeringAcid";

    [DataField]
    public SoundSpecifier? CastSound = new SoundPathSpecifier("/Audio/_RMC14/Xeno/acid_sizzle3.ogg");
}
