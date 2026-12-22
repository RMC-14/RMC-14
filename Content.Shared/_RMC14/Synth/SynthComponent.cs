using Content.Shared._RMC14.Medical.HUD.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.StatusIcon;
using Content.Shared.Tools;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Content.Shared.Whitelist;

namespace Content.Shared._RMC14.Synth;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedSynthSystem), typeof(SharedSynthGenerationSystem))]
public sealed partial class SynthComponent : Component
{
    [DataField]
    public EntProtoId AddComponents = "RMCSynthAddComponents";

    [DataField]
    public EntProtoId RemoveComponents = "RMCSynthRemoveComponents";

    /// <summary>
    /// The final stun duration (after endurance skill) is divided by this number.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float? StunResistance = 2.5f;

    [DataField, AutoNetworkedField]
    public bool CanUseGuns = false;

    [DataField, AutoNetworkedField]
    public bool CanWearArmor = false;

    [DataField, AutoNetworkedField]
    public bool CanUseMeleeWeapons = true;

    /// <summary>
    /// The blood reagent to give the synth.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<ReagentPrototype> NewBloodReagent = "RMCSynthBlood";

    /// <summary>
    /// The damage modifier set to give the synth.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<DamageModifierSetPrototype> NewDamageModifier = "RMCSynth";

    [DataField, AutoNetworkedField]
    public LocId SpeciesName = "rmc-species-name-synth";

    [DataField, AutoNetworkedField]
    public LocId FixedIdentityReplacement = "cm-chatsan-replacement-synth";

    [DataField, AutoNetworkedField]
    public Dictionary<RMCHealthIconTypes, ProtoId<HealthIconPrototype>> HealthIconOverrides = new()
    {
        [RMCHealthIconTypes.Healthy] = "RMCHealthIconHealthySynth",
        [RMCHealthIconTypes.DeadDefib] = "RMCHealthIconDeadSynth",
        [RMCHealthIconTypes.DeadClose] = "RMCHealthIconDeadSynth",
        [RMCHealthIconTypes.DeadAlmost] = "RMCHealthIconDeadSynth",
        [RMCHealthIconTypes.DeadHeart] = "RMCHealthIconDeadSynth",
        [RMCHealthIconTypes.DeadDNR] = "RMCHealthIconDeadDNRSynth",
        [RMCHealthIconTypes.Dead] = "RMCHealthIconDeadSynth",
        [RMCHealthIconTypes.HCDead] = "RMCHealthIconDeadSynth",
    };

    /// <summary>
    /// New brain organ to add when the synth is created.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId<OrganComponent> NewBrain = "RMCOrganSynthBrain";

    /// <summary>
    ///     the robotic heart put in when the synth is made
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId<OrganComponent> NewHeart = "RMCOrganSynthHeart";

    /// <summary>
    ///     the torso organ slot the robotic heart goes in
    /// </summary>
    [DataField, AutoNetworkedField]
    public string NewHeartSlot = "heart";

    /// <summary>
    /// The time it takes to repair the synth.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan RepairTime = TimeSpan.FromSeconds(0.5);

    /// <summary>
    /// The time it takes to repair the synth, if you are the synth.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan SelfRepairTime = TimeSpan.FromSeconds(3);

    [DataField, AutoNetworkedField]
    public FixedPoint2 CritThreshold = FixedPoint2.New(199);

    /// <summary>
    /// The tool quality needed to repair the synth brute damage.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<ToolQualityPrototype> RepairQuality = "Welding";

    [DataField]
    public DamageSpecifier? WelderDamageToRepair = new()
    {
        DamageDict = {
            ["Blunt"] = -15,
            ["Piercing"] = -15,
            ["Slash"] = -15,
        },
    };

    [DataField]
    public DamageSpecifier? CableCoilDamageToRepair = new()
    {
        DamageDict = {
            ["Caustic"] = -15,
            ["Heat"] = -15,
            ["Shock"] = -15,
            ["Cold"] = -15,
        },
    };

    [DataField, AutoNetworkedField]
    public ProtoId<DamageGroupPrototype> WelderDamageGroup = "Brute";

    [DataField, AutoNetworkedField]
    public ProtoId<DamageGroupPrototype> CableCoilDamageGroup = "Burn";

    [DataField, AutoNetworkedField]
    public LocId SynthRebootText = "rmc-species-synth-reset-key-needed";

    [DataField, AutoNetworkedField]
    public LocId SynthTooDamagedText = "rmc-species-synth-reset-key-too-damaged";

    [DataField, AutoNetworkedField]
    public List<ProtoId<DamageGroupPrototype>> ResetKeyHealGroups = new() { "Brute", "Burn" };

    [DataField, AutoNetworkedField]
    public FixedPoint2 ResetKeyHealPerGroup = 12;

    [DataField, AutoNetworkedField]
    public string DamageVisualsColor = "#EEEEEE";

    [DataField]
    public TimeSpan NextUnableUsePopup;

}

