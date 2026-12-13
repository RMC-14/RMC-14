using Content.Shared.Actions;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Barrage;

public sealed partial class XenoDespoilerAcidBarrageActionEvent : InstantActionEvent
{
    [DataField]
    public TimeSpan MaxChargeTime = TimeSpan.FromSeconds(3);

    [DataField]
    public int MinProjectiles = 1;

    [DataField]
    public int MaxProjectiles = 8;

    [DataField]
    public int EmpowerBonusProjectiles = 6;

    [DataField]
    public Angle ScatterDegrees = Angle.FromDegrees(60f);

    [DataField]
    public float ChargingSpeedMultiplier = 0.5f;

    [DataField]
    public EntProtoId<XenoDespoilerAcidBarrageProjectileComponent> ProjectileId = "RMCProjectileDespoilerAcidShot";

    [DataField]
    public float LingeringAcidChance = 0.25f;

    [DataField]
    public float ProjectileSpeed = 12f;

    [DataField]
    public int RandomMinRange = 1;

    [DataField]
    public int RandomMaxRange = 6;

    [DataField]
    public float MinProjectileScale = 0.9f;

    [DataField]
    public float MaxProjectileScale = 1.33f;

    [DataField]
    public TimeSpan PostFireCooldown = TimeSpan.FromSeconds(12);

    [DataField]
    public TimeSpan ChargeGracePeriod = TimeSpan.FromSeconds(30);

    [DataField]
    public SoundSpecifier? ChargeSound = new SoundPathSpecifier("/Audio/_RMC14/Xeno/acid_sizzle1.ogg", AudioParams.Default.WithVolume(-5f));

    [DataField]
    public SoundSpecifier? FireSound = new SoundCollectionSpecifier("XenoSpitAcid", AudioParams.Default.WithVolume(-5f));
}
