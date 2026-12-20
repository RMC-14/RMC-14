using Robust.Shared.Audio;

namespace Content.Shared._RMC14.Botany;

[RegisterComponent]
public sealed partial class FloraDataDiscComponent : Component
{
    public List<PlantGene> Genes = new();
    public string? GeneSource;

    [DataField]
    public SoundSpecifier WipeSound = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");
}
