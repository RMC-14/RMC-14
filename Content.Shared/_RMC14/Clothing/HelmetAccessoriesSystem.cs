using System.Linq;
using Content.Shared._RMC14.Smoke;
using Content.Shared.Clothing;
using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Item.ItemToggle;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Storage;
using Robust.Shared.Containers;

namespace Content.Shared._RMC14.Clothing;

public sealed partial class HelmetAccessoriesSystem : EntitySystem
{
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private ItemToggleSystem _itemToggle = default!;

    private EntityQuery<StorageComponent> _storageQuery;
    private EntityQuery<HelmetAccessoryComponent> _accessoryQuery;

    public override void Initialize()
    {
        base.Initialize();

        _storageQuery = GetEntityQuery<StorageComponent>();
        _accessoryQuery = GetEntityQuery<HelmetAccessoryComponent>();

        SubscribeLocalEvent<HelmetAccessoryHolderComponent, EntInsertedIntoContainerMessage>(OnEntInserted);
        SubscribeLocalEvent<HelmetAccessoryHolderComponent, EntRemovedFromContainerMessage>(OnEntRemoved);
        SubscribeLocalEvent<HelmetAccessoryHolderComponent, GetEquipmentVisualsEvent>(OnGetEquipmentVisuals, after: [typeof(ClothingSystem)]);
        SubscribeLocalEvent<HelmetAccessoryHolderComponent, InventoryRelayedEvent<RMCGasProtectionEvent>>(OnHolderRelayed);

        SubscribeLocalEvent<HelmetAccessoryComponent, ItemToggledEvent>(OnToggled);
    }

    private void OnEntInserted(Entity<HelmetAccessoryHolderComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        _item.VisualsChanged(ent);
    }

    private void OnEntRemoved(Entity<HelmetAccessoryHolderComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        _item.VisualsChanged(ent);
    }

    private void OnToggled(Entity<HelmetAccessoryComponent> ent, ref ItemToggledEvent args)
    {
        if (!TryComp(ent, out TransformComponent? xform) ||
            TerminatingOrDeleted(xform.ParentUid))
        {
            return;
        }

        _item.VisualsChanged(xform.ParentUid);
    }

    private void OnHolderRelayed<T>(Entity<HelmetAccessoryHolderComponent> ent, ref InventoryRelayedEvent<T> args)
        where T : IInventoryRelayEvent
    {
        if (!_storageQuery.TryComp(ent, out var storage))
            return;

        foreach (var contained in storage.Container.ContainedEntities)
        {
            if (_accessoryQuery.HasComp(contained))
                RaiseLocalEvent(contained, args);
        }
    }

    private void OnGetEquipmentVisuals(Entity<HelmetAccessoryHolderComponent> ent, ref GetEquipmentVisualsEvent args)
    {
        if (_inventory.TryGetSlot(args.Equipee, args.Slot, out var slot) &&
            (slot.SlotFlags & ent.Comp.Slot) == 0)
        {
            return;
        }

        if (!_storageQuery.TryComp(ent.Owner, out var storage))
            return;

        // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
        if (storage.Container == null)
            return;

        var accessories = new List<(EntityUid Uid, HelmetAccessoryComponent Comp)>();
        foreach (var item in storage.Container.ContainedEntities)
        {
            if (_accessoryQuery.TryComp(item, out var comp))
                accessories.Add((item, comp));
        }

        // Lower DrawOrder is drawn first (underneath).
        // so accessories with the same DrawOrder keep their insertion order.
        var index = 0;
        foreach (var (item, accessoryComp) in accessories.OrderBy(a => a.Comp.DrawOrder))
        {
            var layer = $"enum.{nameof(HelmetAccessoryLayers)}.{HelmetAccessoryLayers.Helmet}{index}_{Name(ent.Owner)}";

            var rsi = _itemToggle.IsActivated(item) && accessoryComp.ToggledRsi != null
                ? (ent.Comp.IsHat && accessoryComp.HatToggledRsi != null ? accessoryComp.HatToggledRsi : accessoryComp.ToggledRsi)
                : (ent.Comp.IsHat && accessoryComp.HatRsi != null ? accessoryComp.HatRsi : accessoryComp.Rsi);

            args.Layers.Add((layer, new PrototypeLayerData
            {
                RsiPath = rsi.RsiPath.ToString(),
                State = rsi.RsiState,
                Visible = true,
                Offset = accessoryComp.Offset,
            }));

            index++;
        }
    }
}
