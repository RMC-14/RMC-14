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
}
