using Content.Shared._RMC14.Marines.Skills;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Medical.Surgery.Steps;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMSurgerySystem))]
[EntityCategory("SurgerySteps")]
public sealed partial class CMSurgeryStepComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntProtoId<SkillDefinitionComponent> SkillType = "RMCSkillSurgery";

    [DataField, AutoNetworkedField]
    public int Skill = 1;

    [DataField, AutoNetworkedField]
    public bool IgnoreSurface;

    [DataField]
    public EntProtoId<CMSurgeryStepComponent>? ValidationStep;

    [DataField]
    public ComponentRegistry? Tool;

    [DataField]
    public List<CMSurgeryStepReplacement>? ReplacementSteps;

    [DataField]
    public ComponentRegistry? Add;

    [DataField]
    public ComponentRegistry? Remove;

    [DataField]
    public ComponentRegistry? BodyRemove;

    [DataField, AutoNetworkedField]
    public SoundSpecifier? StartSound;

    [DataField, AutoNetworkedField]
    public SoundSpecifier? EndSound;
}

[DataRecord]
public readonly partial record struct CMSurgeryStepReplacement(
    [property: DataField(required: true)] EntProtoId<CMSurgeryStepComponent> Replacement,
    [property: DataField(required: true)] ComponentRegistry Tool
);
