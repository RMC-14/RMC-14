using Content.Shared.Chat.Prototypes;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Body.Organs;

/// <summary>
///     on a mob while it still has breaths to miss,
///     it doesnt get its breath back until theyre all missed
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(RMCOrganSystem))]
public sealed partial class RMCLostBreathComponent : Component
{
    [DataField, AutoNetworkedField]
    public int Breaths;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextBreath;

    [DataField, AutoNetworkedField]
    public TimeSpan BreathEvery = TimeSpan.FromSeconds(6);

    [DataField, AutoNetworkedField]
    public ProtoId<DamageTypePrototype> DamageType = "Asphyxiation";

    [DataField, AutoNetworkedField]
    public FixedPoint2 Damage = 1;

    [DataField, AutoNetworkedField]
    public float GaspChance = 0.2f;

    [DataField, AutoNetworkedField]
    public ProtoId<EmotePrototype> GaspEmote = "Gasp";
}
