using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Chemistry.Generation;

public sealed partial class RMCLuminescentReactionEffect : RMCReactionIndicatorEffect<RMCLuminescentReactionEffect>
{
    [DataField]
    public EntProtoId Glow = "RMCChemGlow";

    [DataField]
    public float PopupChance = 0.5f;

    [DataField]
    public Color FallbackColor = Color.FromHex("#f88818");

    [DataField]
    public float AmountMultiplier = 2;

    [DataField]
    public float RangeOffset = 3;

    [DataField]
    public float MinRange = 1.4f;

    [DataField]
    public float MaxRange = 15;

    [DataField]
    public float BaseEnergy = 1;

    [DataField]
    public float EnergyPerRoot = 0.1f;

    [DataField]
    public float MaxEnergy = 5;

    [DataField]
    public TimeSpan MinLifetime = TimeSpan.FromSeconds(6);
}
