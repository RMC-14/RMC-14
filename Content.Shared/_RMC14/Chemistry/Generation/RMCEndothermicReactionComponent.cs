using Content.Shared.Chemistry.Reaction;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._RMC14.Chemistry.Generation;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
[Access(typeof(RMCEndothermicReactionSystem))]
public sealed partial class RMCEndothermicReactionComponent : Component
{
    [DataField, AutoNetworkedField]
    public ProtoId<ReactionPrototype> Reaction;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan NextTick;

    [DataField, AutoNetworkedField]
    public bool Active;
}
