using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Dropship.Weapon;

[Serializable, NetSerializable]
public enum DropshipTerminalWeaponsUi
{
    Key,
}

[Serializable, NetSerializable]
public enum DropshipTerminalWeaponsScreen
{
    Main = 0,
    Equip,
    Target,
    Strike,
    StrikeWeapon,
    Cams,
    SelectingWeapon,
    Medevac,
    Fulton,
    Paradrop,
    Spotlight,
    TacMap,
    EquipmentDeployer,
    Launch,
    FireMissionCreate,
    FireMissionView,
    FireMissionEdit,
    FireMissionDelete,
    StrikeFireMission,
    StrikeVector,
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsChangeScreenMsg(bool first, DropshipTerminalWeaponsScreen screen) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly DropshipTerminalWeaponsScreen Screen = screen;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsQuickModeMsg(bool first, bool enabled) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly bool Enabled = enabled;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsChooseWeaponMsg(bool first, NetEntity weapon) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly NetEntity Weapon = weapon;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsChooseMedevacMsg(bool first) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsChooseFultonMsg(bool first) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsChooseParaDropMsg(bool first) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsChooseSpotlightMsg(bool first, NetEntity slot) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly NetEntity Slot = slot;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsChooseLaunchBayMsg(bool first, NetEntity slot) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly NetEntity Slot = slot;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsChooseEquipmentDeployerMsg(bool first, NetEntity slot) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly NetEntity Slot = slot;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsExitMsg(bool first) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsCancelMsg(bool first) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsAdjustOffsetMsg(Direction direction) : BoundUserInterfaceMessage
{
    public readonly Direction Direction = direction;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsResetOffsetMsg : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsFireMsg(bool first) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsNightVisionMsg(bool on) : BoundUserInterfaceMessage
{
    public readonly bool On = on;
}

[Serializable, NetSerializable]
public enum DropshipWeaponsList : byte
{
    Targets,
    Medevac,
    Fulton,
    FireMissions,
    StrikeMissions,
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsSetPageMsg(bool first, DropshipWeaponsList list, int page) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly DropshipWeaponsList List = list;
    public readonly int Page = page;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsFilterMsg(bool first, DropshipTargetSource? source, string? search = null, bool showHidden = false) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly DropshipTargetSource? Source = source;
    public readonly string? Search = search;
    public readonly bool ShowHidden = showHidden;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsHideTargetMsg(NetEntity target, bool hide) : BoundUserInterfaceMessage
{
    public readonly NetEntity Target = target;
    public readonly bool Hide = hide;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsTargetsSelectMsg(NetEntity target) : BoundUserInterfaceMessage
{
    public readonly NetEntity Target = target;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsMedevacSelectMsg(NetEntity target) : BoundUserInterfaceMessage
{
    public readonly NetEntity Target = target;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsFultonSelectMsg(NetEntity target) : BoundUserInterfaceMessage
{
    public readonly NetEntity Target = target;
}

[Serializable, NetSerializable]
public sealed class DropShipTerminalWeaponsParaDropTargetSelectMsg(bool on) : BoundUserInterfaceMessage
{
    public readonly bool On = on;
}

[Serializable, NetSerializable]
public sealed class DropShipTerminalWeaponsSpotlightToggleMsg(bool first, bool on) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly bool On = on;
}

[Serializable, NetSerializable]
public sealed class DropShipTerminalWeaponsEquipmentDeployToggleMsg(bool first, bool deploy) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly bool Deploy = deploy;
}

[Serializable, NetSerializable]
public sealed class DropShipTerminalWeaponsEquipmentAutoDeployToggleMsg(bool first, bool autoDeploy) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly bool AutoDeploy = autoDeploy;
}

[Serializable, NetSerializable]
public sealed class DropShipTerminalWeaponsLaunchOrdnanceMsg(bool first) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsCreateFireMissionMsg(bool first, string name, int lengthTiles) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly string Name = name;
    public readonly int LengthTiles = lengthTiles;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsViewFireMissionMsg(bool first, int id) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly int Id = id;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsSetFireMissionLengthMsg(bool first, int missionId, int lengthTiles) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly int MissionId = missionId;
    public readonly int LengthTiles = lengthTiles;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsEditFireMissionMsg(bool first, int missionId, NetEntity weapon, int step, int? offset) : BoundUserInterfaceMessage
{
    public readonly NetEntity Weapon = weapon;
    public readonly bool First = first;
    public readonly int MissionId = missionId;
    public readonly int Step = step;
    public readonly int? Offset = offset;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsDeleteFireMissionMsg(bool first, int missionId) : BoundUserInterfaceMessage
{
    public readonly int MissionId = missionId;
    public readonly bool First = first;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsSelectFireMissionMsg(bool first, int id) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly int Id = id;
}

[Serializable, NetSerializable]
public sealed class DropshipTerminalWeaponsSelectStrikeVectorMsg(bool first, Direction direction) : BoundUserInterfaceMessage
{
    public readonly bool First = first;
    public readonly Direction Direction = direction;
}
