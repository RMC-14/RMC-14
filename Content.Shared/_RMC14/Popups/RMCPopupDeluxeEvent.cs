using Content.Shared.Popups;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Popups;

[Serializable, NetSerializable]
public sealed class RMCPopupDeluxeEvent(string message, PopupType type, bool cursor) : PopupEvent(message, type)
{
    public readonly bool Cursor = cursor;
}
