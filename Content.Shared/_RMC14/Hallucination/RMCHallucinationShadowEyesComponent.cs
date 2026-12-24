namespace Content.Shared._RMC14.Hallucination;

[RegisterComponent]
public sealed partial class RMCHallucinationShadowEyesComponent : Component
{
    [DataField]
    public float CellSize = 3;

    [DataField]
    public float Chance = 0.15f;

    [DataField]
    public TimeSpan Period = TimeSpan.FromSeconds(26);

    [DataField]
    public float VisibleFraction = 0.75f;

    [DataField]
    public TimeSpan BlinkEvery = TimeSpan.FromSeconds(4.5);

    [DataField]
    public float Darkness = 0.02f;

    [DataField]
    public float MaxAlpha = 0.8f;

    [DataField]
    public Color EyeColor = Color.FromHex("#E8DC9A");

    [DataField]
    public Color AltEyeColor = Color.FromHex("#C8281E");

    [DataField]
    public float AltEyeChance = 0.25f;

    [DataField]
    public float SwarmSize = 3;

    [DataField]
    public float SwarmChance = 0.08f;

    [DataField]
    public float SwarmDensity = 0.6f;

    [DataField]
    public TimeSpan SwarmPeriod = TimeSpan.FromSeconds(60);

    [DataField]
    public TimeSpan SwarmDuration = TimeSpan.FromSeconds(15);

    [DataField]
    public float PlayerVanishRange = 1.5f;

    [DataField]
    public float FlinchRange = 3.5f;

    [DataField]
    public float CursorVanishRange = 1;

    [DataField]
    public float FullIntensityRemaining = 60;

    [DataField]
    public float MinIntensity = 0.35f;

    [DataField]
    public float FadeIn = 3;

    [DataField]
    public float FadeOut = 2;
}
