using Content.Shared.Popups;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Popups;

[Serializable, NetSerializable]
public sealed class RMCPopupDeluxeOthersEvent(string message, PopupType type, NetEntity target)
    : PopupEvent(message, type)
{
    public readonly NetEntity Target = target;
}
