using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Chemistry.Generation;

public sealed partial class RMCExothermicReactionEffect : RMCReactionIndicatorEffect<RMCExothermicReactionEffect>
{
    [DataField]
    public ProtoId<ReagentPrototype> Coolant = "Water";

    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    [DataField]
    public int BaseRadius = 1;

    [DataField]
    public int BaseIntensity = 3;

    [DataField]
    public int Duration = 2;

    [DataField]
    public int MultiplierPerStep = 6;

    [DataField]
    public EntProtoId Smoke = "RMCSmokeBad";

    [DataField]
    public Color FallbackColor = Color.FromHex("#f88818");

    [DataField]
    public SoundSpecifier? WarningSound = new SoundPathSpecifier("/Audio/Items/hiss.ogg");

    [DataField]
    public SoundSpecifier? CombustSound = new SoundPathSpecifier("/Audio/_RMC14/Weapons/Guns/Flamer/gun_flamethrower1.ogg");
}
