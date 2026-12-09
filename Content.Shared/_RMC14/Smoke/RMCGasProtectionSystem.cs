using Content.Shared._RMC14.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Content.Shared.Storage;

namespace Content.Shared._RMC14.Smoke;

public sealed partial class RMCGasProtectionSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;

    private static readonly string[] ChemSmokeSlots = ["mask", "eyes", "head"];

    public bool BlocksChemSmoke(EntityUid smoke, EntityUid mob)
    {
        if (!HasComp<RMCChemSmokeComponent>(smoke))
            return false;

        foreach (var slot in ChemSmokeSlots)
        {
            if (_inventory.TryGetSlotEntity(mob, slot, out var item) && BlocksGas(item.Value))
                return true;
        }

        return false;
    }

    private bool BlocksGas(EntityUid item)
    {
        if (TryComp<MaskComponent>(item, out var mask) && mask.IsToggled)
            return false;

        if (HasComp<RMCBlockGasEffectComponent>(item))
            return true;

        if (!TryComp<StorageComponent>(item, out var storage))
            return false;

        foreach (var contained in storage.Container.ContainedEntities)
        {
            if (HasComp<HelmetAccessoryComponent>(contained) && HasComp<RMCBlockGasEffectComponent>(contained))
                return true;
        }

        return false;
    }
}
