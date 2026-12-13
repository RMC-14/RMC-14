namespace Content.Shared._RMC14.Xenonids.Evolution;

[RegisterComponent]
[Access(typeof(XenoEvolutionSystem))]
public sealed partial class XenoRaffleTicketsComponent : Component
{
    [DataField]
    public EntityUid? Mind;

    [DataField]
    public int DrawsLost;
}
