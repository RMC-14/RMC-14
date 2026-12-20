using Content.Shared.Chat.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Body.Bones;

/// <summary>
///     lets hits break the bones in the mobs limbs and the broken ones are kept on the limb health component,
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(RMCBonesSystem))]
public sealed partial class RMCBonesComponent : Component
{
    /// <summary>
    ///     the brute of a hit gets multiplied by this before the internal armour cuts it down
    /// </summary>
    [DataField, AutoNetworkedField]
    public double BreakDamageMultiplier = 3;

    /// <summary>
    ///     the chance to break for each point of the hit that got past the internal armour,
    ///     0.02 is 2 percent a point
    /// </summary>
    [DataField, AutoNetworkedField]
    public double BreakChancePerDamage = 0.02;

    [DataField, AutoNetworkedField]
    public SoundSpecifier BreakSound = new SoundCollectionSpecifier("RMCBoneBreak", AudioParams.Default.WithVolume(-7f).WithVariation(0.05f));

    [DataField, AutoNetworkedField]
    public ProtoId<EmotePrototype> ScreamEmote = "Scream";

    [DataField, AutoNetworkedField]
    public TimeSpan ScreamCooldown = TimeSpan.FromSeconds(10);

    [DataField, AutoNetworkedField]
    public float ScreamChance = 0.4f;

    [DataField, AutoNetworkedField]
    public FixedPoint2 ScreamMinBrute = 10;

    /// <summary>
    ///     move slow each broken bone in the legs feet or body adds,
    ///     they all get added up first and turned into one speed multiplier so two breaks dont multiply each other
    /// </summary>
    [DataField, AutoNetworkedField]
    public float BrokenSlowdown = 1.5f;

    /// <summary>
    ///     move slow each splinted one adds instead
    /// </summary>
    [DataField, AutoNetworkedField]
    public float SplintedSlowdown = 0.5f;

    /// <summary>
    ///     how often a mob with a broken bone that isnt splinted gets a chance to drop things or fall over
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan BrokenEffectsEvery = TimeSpan.FromSeconds(2);

    /// <summary>
    ///     the chance each time for each broken arm or hand to make that hand drop what its holding
    /// </summary>
    [DataField, AutoNetworkedField]
    public float DropChance = 0.15f;

    /// <summary>
    ///     the chance each time to fall over when neither leg can hold the mob up
    /// </summary>
    [DataField, AutoNetworkedField]
    public float FallChance = 0.02f;

    [DataField, AutoNetworkedField]
    public TimeSpan FallKnockdown = TimeSpan.FromSeconds(10);

    /// <summary>
    ///     a mob that moved this recently counts as walking on its breaks
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan WalkingWindow = TimeSpan.FromSeconds(1.5);

    /// <summary>
    ///     the chance each time for each broken limb with organs inside
    /// </summary>
    [DataField, AutoNetworkedField]
    public float WalkingOrganDamageChance = 0.15f;

    [DataField, AutoNetworkedField]
    public int WalkingOrganDamageMin = 3;

    [DataField, AutoNetworkedField]
    public int WalkingOrganDamageMax = 5;

    /// <summary>
    ///     a hit on a splinted limb needs more brute than this landing on it to have a chance of pulling the splint apart
    /// </summary>
    [DataField, AutoNetworkedField]
    public FixedPoint2 SplintBreakMinBrute = 5;

    /// <summary>
    ///     the chance a hit like that pulls the splint apart,
    ///     each point of brute adds splint break chance per brute on top
    /// </summary>
    [DataField, AutoNetworkedField]
    public float SplintBreakChance = 0.5f;

    [DataField, AutoNetworkedField]
    public float SplintBreakChancePerBrute = 0.025f;

    [DataField, AutoNetworkedField]
    public SoundSpecifier SplintBreakSound = new SoundPathSpecifier("/Audio/_RMC14/Medical/splintbreaks.ogg", AudioParams.Default.WithVolume(-14f));

    /// <summary>
    ///     how long taking splints off takes before the medical skill speeds it up
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan SplintRemoveDelay = TimeSpan.FromSeconds(4);

    /// <summary>
    ///     what you get back for each splint taken off
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId<RMCSplintComponent> SplintItem = "RMCSplint1";

    /// <summary>
    ///     what you get back for each nanosplint taken off
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId<RMCSplintComponent> NanosplintItem = "RMCNanosplint1";
}
