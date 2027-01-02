namespace Content.Server._RMC14.Chemistry.Generation;

[RegisterComponent, Access(typeof(RMCChemistryResearchSystem))]
public sealed partial class RMCArchivedReportComponent : Component
{
    [DataField]
    public int Revision;
}
