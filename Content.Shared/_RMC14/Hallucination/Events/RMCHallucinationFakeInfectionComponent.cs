using Content.Shared.Popups;

namespace Content.Shared._RMC14.Hallucination.Events;

[RegisterComponent]
public sealed partial class RMCHallucinationFakeInfectionComponent : Component
{
    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(60);

    [DataField]
    public TimeSpan FirstSymptomMin = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan FirstSymptomMax = TimeSpan.FromSeconds(5);

    [DataField]
    public TimeSpan SymptomMin = TimeSpan.FromSeconds(8);

    [DataField]
    public TimeSpan SymptomMax = TimeSpan.FromSeconds(15);

    [DataField]
    public List<RMCHallucinationInfectionStage> Stages = new()
    {
        new(0.33f, new List<LocId> { "rmc-xeno-infection-minorpain-stomach", "rmc-xeno-infection-minorpain-chest" }),
        new(0.66f, new List<LocId> { "rmc-xeno-infection-throat-sore", "rmc-xeno-infection-throat-mucous", "rmc-xeno-infection-muscle-ache", "rmc-xeno-infection-muscle-ache" }),
        new(0.9f, new List<LocId> { "rmc-xeno-infection-majorpain-chest", "rmc-xeno-infection-majorpain-breathing", "rmc-xeno-infection-majorpain-heart" }),
        new(1f, new List<LocId> { "rmc-xeno-infection-shakes-self" }, PopupType.MediumCaution),
    };

    [DataField]
    public LocId BurstMessage = "rmc-xeno-infection-burst-soon-self";
}

[DataDefinition]
public sealed partial class RMCHallucinationInfectionStage
{
    [DataField]
    public float Until = 1;

    [DataField]
    public List<LocId> Messages = new();

    [DataField]
    public PopupType Popup = PopupType.SmallCaution;

    public RMCHallucinationInfectionStage()
    {
    }

    public RMCHallucinationInfectionStage(float until, List<LocId> messages, PopupType popup = PopupType.SmallCaution)
    {
        Until = until;
        Messages = messages;
        Popup = popup;
    }
}
