using Content.Shared.Containers.ItemSlots;

namespace Content.Shared._RMC14.Weapons.Ranged.Ammo;

/// <summary>
/// Event raised on the slot entity when the itemslot whitelist or blacklist fails.
/// </summary>
/// <param name="SlotEntity"></param>
/// <param name="Item"></param>
/// <param name="User"></param>
/// <param name="Slot"></param>
[ByRefEvent]
public record struct ItemSlotWhitelistFailEvent(EntityUid SlotEntity, EntityUid Item, EntityUid? User, ItemSlot Slot);
