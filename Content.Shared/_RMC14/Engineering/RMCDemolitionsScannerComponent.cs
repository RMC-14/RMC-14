using Content.Shared._RMC14.Marines.Skills;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Engineering;

[RegisterComponent]
public sealed partial class RMCDemolitionsScannerComponent : Component
{
    [DataField]
    public EntProtoId<SkillDefinitionComponent> Skill = "RMCSkillEngineer";

    [DataField]
    public int SkillLevel = 1;

    [DataField]
    public int EntityScanLimit = 32;

    [DataField]
    public SoundSpecifier ScanSound = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");

    public string? LastScan;
}
