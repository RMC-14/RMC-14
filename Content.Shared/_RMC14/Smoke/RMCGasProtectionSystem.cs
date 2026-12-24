using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;

namespace Content.Shared._RMC14.Smoke;

public sealed partial class RMCGasProtectionSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;

    private const SlotFlags GasProtectionSlots = SlotFlags.MASK | SlotFlags.EYES | SlotFlags.HEAD;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<InventoryComponent, RMCGasProtectionEvent>(_inventory.RelayEvent);
        SubscribeLocalEvent<RMCBlockGasEffectComponent, InventoryRelayedEvent<RMCGasProtectionEvent>>(OnBlockGasRelayed);
    }

    private void OnBlockGasRelayed(Entity<RMCBlockGasEffectComponent> ent, ref InventoryRelayedEvent<RMCGasProtectionEvent> args)
    {
        if (TryComp<MaskComponent>(ent, out var mask) && mask.IsToggled)
            return;

        args.Args.Protected = true;
    }

    public bool IsGasProtected(EntityUid mob)
    {
        var ev = new RMCGasProtectionEvent(GasProtectionSlots);
        RaiseLocalEvent(mob, ref ev);
        return ev.Protected;
    }
}
