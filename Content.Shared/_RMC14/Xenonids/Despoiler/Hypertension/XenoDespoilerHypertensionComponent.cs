using Content.Shared._RMC14.Xenonids.Projectile.Spit.Charge;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Xenonids.Despoiler.Hypertension;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class XenoDespoilerHypertensionComponent : Component
{
    [DataField, AutoNetworkedField]
    public int MaxStacks = 4;

    [DataField, AutoNetworkedField]
    public int Stacks;

    [DataField, AutoNetworkedField]
    public float Points;

    [DataField]
    public float PointsPerStack = 200;

    [DataField]
    public float PointsPerSlash = 100;

    [DataField, AutoNetworkedField]
    public TimeSpan DecayDelay = TimeSpan.FromSeconds(10);

    [DataField, AutoNetworkedField]
    public TimeSpan DecayEvery = TimeSpan.FromSeconds(2);

    [DataField, AutoNetworkedField]
    public float BonusBurnPerStack = 5;

    [DataField, AutoNetworkedField]
    public int EnhanceStacksThreshold = 3;

    [DataField, AutoNetworkedField]
    public ProtoId<DamageTypePrototype> DamageType = "Heat";

    [DataField, AutoNetworkedField]
    public Color EmpoweredColor = Color.FromHex("#CF4040");

    [DataField, AutoNetworkedField]
    public EntProtoId<XenoAcidTypeComponent> Acid = "RMCWeakLingeringAcid";

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan LastCombatAt;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan LastDecayAt;
}

[Serializable, NetSerializable]
public enum CatalyzeVisuals
{
    Bubbles
}
