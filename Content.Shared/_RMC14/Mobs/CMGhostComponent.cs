using Content.Shared.Actions;
using Content.Shared.Ghost;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RMC14.Mobs;

[RegisterComponent, NetworkedComponent, Access([typeof(SharedRMCGhostSystem), typeof(SharedGhostSystem)])]
[AutoGenerateComponentState(true)]
public sealed partial class CMGhostComponent : Component
{
    [DataField]
    public EntProtoId ToggleMarineHud = "ActionToggleMarineHud";

    [DataField, AutoNetworkedField]
    public EntityUid? ToggleMarineHudEntity;

    [DataField]
    public EntProtoId ToggleXenoHud = "ActionToggleXenoHud";

    [DataField, AutoNetworkedField]
    public EntityUid? ToggleXenoHudEntity;

    [DataField]
    public EntProtoId ToggleDeadChat = "RMCActionToggleDeadChat";

    [DataField, AutoNetworkedField]
    public EntityUid? ToggleDeadChatEntity;

    [DataField, AutoNetworkedField]
    public TimeSpan? PostDeathChatMutedUntil;

    [DataField]
    public EntProtoId FindParasite = "ActionFindParasite";

    [DataField, AutoNetworkedField]
    public EntityUid? FindParasiteEntity;
}


public sealed partial class ToggleMarineHudActionEvent : InstantActionEvent { }

public sealed partial class ToggleXenoHudActionEvent : InstantActionEvent { }

public sealed partial class ToggleDeadChatActionEvent : InstantActionEvent;
