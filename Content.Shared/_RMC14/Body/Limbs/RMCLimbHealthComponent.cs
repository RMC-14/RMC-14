using Content.Shared._RMC14.Body.Zones;
using Robust.Shared.GameStates;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Body.Limbs;

/// <summary>
///     splits the mob's brute and burn across its limbs
///     the totals stay on the damageable component and the limbs always add up to them
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCLimbHealthSystem))]
public sealed partial class RMCLimbHealthComponent : Component
{
    /// <summary>
    ///     the damage and flags like a broken bone for every limb that has any so healthy limbs never get sent,
    ///     flags live here rather than on the body parts because clients dont always know another mobs parts,
    ///     eyes and mouth count as the head so they never get an entry
    /// </summary>
    [DataField, AutoNetworkedField]
    public Dictionary<RMCTargetZone, RMCLimb> Limbs = new();

    /// <summary>
    ///     one bit per zone for every limb the mob still has,
    ///     the server fills it in when body parts are attached or removed so hits never have to look through the body
    /// </summary>
    [DataField, AutoNetworkedField]
    public ushort PresentLimbs;

    /// <summary>
    ///     one bit per zone for every limb with an organ inside that can be hurt,
    ///     the server fills it in when body parts or organs are put in or taken out
    /// </summary>
    [DataField, AutoNetworkedField]
    public ushort OrganLimbs;

    // the human limbs and also where a stray hit lands on mobs that dont track limb health
    public static readonly IReadOnlyDictionary<RMCTargetZone, RMCLimbDefinition> DefaultDefinitions =
        new Dictionary<RMCTargetZone, RMCLimbDefinition>
        {
            [RMCTargetZone.Chest] = new(200, null, 70, 0.4f, 30),
            [RMCTargetZone.Abdomen] = new(200, RMCTargetZone.Chest, 30, 0.4f, 30),
            [RMCTargetZone.Head] = new(60, RMCTargetZone.Chest, 15, 0.2f, 30),
            [RMCTargetZone.LeftArm] = new(35, RMCTargetZone.Chest, 25, 0.05f, 20),
            [RMCTargetZone.RightArm] = new(35, RMCTargetZone.Chest, 25, 0.05f, 20),
            [RMCTargetZone.LeftHand] = new(30, RMCTargetZone.LeftArm, 7, 0.05f, 20),
            [RMCTargetZone.RightHand] = new(30, RMCTargetZone.RightArm, 7, 0.05f, 20),
            [RMCTargetZone.LeftLeg] = new(35, RMCTargetZone.Abdomen, 25, 0.05f, 20),
            [RMCTargetZone.RightLeg] = new(35, RMCTargetZone.Abdomen, 25, 0.05f, 20),
            [RMCTargetZone.LeftFoot] = new(30, RMCTargetZone.LeftLeg, 10, 0.05f, 20),
            [RMCTargetZone.RightFoot] = new(30, RMCTargetZone.RightLeg, 10, 0.05f, 20),
        };

    [DataField]
    public Dictionary<RMCTargetZone, RMCLimbDefinition> Definitions = new(DefaultDefinitions);

    /// <summary>
    ///     where something thrown lands when nobody aimed it like stuff flung by an explosion
    /// </summary>
    [DataField, AutoNetworkedField]
    public RMCTargetZone UnaimedThrowZone = RMCTargetZone.Chest;

    /// <summary>
    ///     how often an unaimed throw lands on that zone instead of a random other limb
    /// </summary>
    [DataField, AutoNetworkedField]
    public float UnaimedThrowZoneChance = 0.75f;

    /// <summary>
    ///     internal armour the mob gets on every limb for each endurance level
    /// </summary>
    [DataField]
    public int InternalArmorPerEndurance = 5;

    /// <summary>
    ///     every this much internal armour cuts a hit getting inside a limb down one step
    /// </summary>
    [DataField]
    public int InternalArmorStep = 5;

    /// <summary>
    ///     how hard one step cuts on a limb with no brute on it, 0.1 takes off about a tenth,
    ///     it fades to nothing as the limb fills up with brute
    /// </summary>
    [DataField]
    public double InternalArmorStepStrength = 0.1;

    /// <summary>
    ///     the chance a hit on a limb with organs inside hurts one of them for each point of it that gets past the internal armour
    /// </summary>
    [DataField]
    public double OrganHitChancePerDamage = 2.0 / 900;

    /// <summary>
    ///     the chance added for each point of brute the limb already had before the hit
    /// </summary>
    [DataField]
    public double OrganHitChancePerBrute = 0.0005;

    /// <summary>
    ///     how much internal armour a sharp hit like a slash gets past when it tries to hurt an organ
    /// </summary>
    [DataField]
    public int SharpOrganPenetration = 10;

    // set by SetNextHit right before a damage call and used up by it
    [ViewVariables]
    public RMCLimbHit? NextHit;

    [ViewVariables]
    public GameTick NextHitTick;

    // where the damage being applied right now lands, decided before armour runs
    [ViewVariables]
    public RMCLimbHit? CurrentHit;

    [ViewVariables]
    public GameTick CurrentHitTick;
}
