using Content.Shared.Inventory;

namespace Content.Shared._RMC14.Smoke;

[ByRefEvent]
public record struct RMCGasProtectionEvent(SlotFlags TargetSlots, bool Protected = false) : IInventoryRelayEvent;
