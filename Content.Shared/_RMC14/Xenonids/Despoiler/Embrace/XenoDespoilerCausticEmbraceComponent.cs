using Content.Shared._RMC14.Xenonids.Despoiler.Lingering;
using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Damage;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Embrace;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(XenoDespoilerCausticEmbraceSystem))]
public sealed partial class XenoDespoilerCausticEmbraceComponent : Component
{
    [DataField, AutoNetworkedField]
    public float NormalRange = 1.5f;

    [DataField, AutoNetworkedField]
    public float EmpoweredRange = 5;

    [DataField]
    public DamageSpecifier SplashDamage = new()
    {
        DamageDict = { ["Heat"] = 30 },
    };

    [DataField]
    public DamageSpecifier EmpoweredDamage = new()
    {
        DamageDict = { ["Slash"] = 25 },
    };

    [DataField, AutoNetworkedField]
    public float LingeringAcidChance = 0.3f;

    [DataField, AutoNetworkedField]
    public TimeSpan EmpoweredParalyzeDuration = TimeSpan.FromSeconds(2);

    [DataField, AutoNetworkedField]
    public float SplashScanSize = 3f;

    [DataField, AutoNetworkedField]
    public EntProtoId<TimedDespawnComponent> TelegraphProto = "RMCEffectDespoilerCausticTelegraph";

    [DataField, AutoNetworkedField]
    public EntProtoId<XenoDespoilerLingeringAcidComponent> LingeringAcidProto = "RMCEffectDespoilerLingeringAcid";

    [DataField, AutoNetworkedField]
    public ProtoId<EmotePrototype> Emote = "XenoRoar";

    [DataField, AutoNetworkedField]
    public EntProtoId<XenoAcidTypeComponent> Acid = "RMCWeakLingeringAcid";

    [DataField, AutoNetworkedField]
    public EntProtoId Effect = "RMCEffectExtraSlash";

    [DataField, AutoNetworkedField]
    public SoundSpecifier AcidDamageSound = new SoundPathSpecifier("/Audio/_RMC14/Xeno/acid_impact1.ogg", AudioParams.Default.WithVolume(-10f));

    [DataField, AutoNetworkedField]
    public SoundSpecifier EmpoweredDamageSound = new SoundCollectionSpecifier("RCMXenoClaw");
}
