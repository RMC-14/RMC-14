using Content.Shared._RMC14.Marines.Skills;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Medical.Surgery.Tools;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class RMCSurgeryToolComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntProtoId<SkillDefinitionComponent> SkillType = "RMCSkillSurgery";

    [DataField, AutoNetworkedField]
    public int Skill = 1;

    [DataField, AutoNetworkedField]
    public SoundSpecifier? StartSound;

    [DataField, AutoNetworkedField]
    public SoundSpecifier? EndSound;

    [DataField, AutoNetworkedField]
    public bool OpenSurgeryMenu = false;

    [DataField, AutoNetworkedField]
    public bool Consumable;

    [DataField, AutoNetworkedField]
    public int ConsumableAmount = 1;

    [DataField, AutoNetworkedField]
    public bool ConsumeWholeItem;
}

[DataRecord]
[Serializable, NetSerializable]
public readonly partial record struct RMCSurgeryStepToolOverride(
    [property: DataField(required: true)] EntProtoId Step,
    EntProtoId<RMCSurgeryToolQualityComponent>? Quality = null,
    float SpeedMultiplier = 1f
);

[Serializable, NetSerializable]
public enum RMCSurgeryToolKind : byte
{
    Retractor,
    Hemostat,
    Cautery,
    Drill,
    Scalpel,
    BoneSaw,
    BoneGel,
    ScalpelManager,
    LaserScalpel,
    PictSystem,
    FixOVein,
    Graft,
}

[Serializable, NetSerializable]
public enum RMCSurgeryToolQuality : byte
{
    Awful,
    BadSubstitute,
    Substitute,
    Suboptimal,
    Ideal,
}

public readonly record struct RMCSurgeryToolTypeResolved(
    RMCSurgeryToolKind Kind,
    RMCSurgeryToolQuality Quality,
    float SpeedMultiplier
);
