namespace Content.Shared._RMC14.Medical.Surgery;

[RegisterComponent]
[Access(typeof(SharedCMSurgerySystem))]
public sealed partial class CMSurgerySkillComponent : Component
{
    [DataField(required: true)]
    public List<CMSurgerySkillLevelModifier> Levels = new();

    [DataField(required: true)]
    public float DefaultToolSpeedMultiplier;
}

[DataRecord]
public readonly partial record struct CMSurgerySkillLevelModifier(
    [property: DataField(required: true)] int Level,
    [property: DataField(required: true)] int SuccessCompensation,
    [property: DataField(required: true)] float SpeedMultiplier);
