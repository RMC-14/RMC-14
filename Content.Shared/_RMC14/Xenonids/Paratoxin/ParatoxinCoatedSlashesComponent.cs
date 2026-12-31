using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Xenonids.Paratoxin;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ParatoxinCoatedSlashesComponent : Component
{
    [DataField, AutoNetworkedField]
    public int? NumberOfSlashes;

    [DataField, AutoNetworkedField]
    public int StacksPerSlash;

    [DataField, AutoNetworkedField]
    public TimeSpan ExpiresAt;

    [DataField, AutoNetworkedField]
    public EntProtoId SlashEffect = "RMCWeaponArcXenoToxicSlash";

    [DataField, AutoNetworkedField]
    public EntProtoId TailEffect = "RMCEffectTailHitToxicSlash";

    [DataField, AutoNetworkedField]
    public EntProtoId TailTelegraph = "RMCEffectXenoTelegraphPierceToxicSlash";
}
