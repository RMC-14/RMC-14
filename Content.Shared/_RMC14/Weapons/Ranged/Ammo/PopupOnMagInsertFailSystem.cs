using Content.Shared.Popups;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Shared._RMC14.Weapons.Ranged.Ammo;

/// <summary>
/// Makes a popup when a mag doesn't fit into the gun
/// </summary>
public sealed partial class PopupOnMagInsertFailSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    [SubscribeLocalEvent]
    private void OnMagInsertAttempt(Entity<PopupOnMagInsertFailComponent> ent, ref ItemSlotWhitelistFailEvent args)
    {
        if (args.Slot.ContainerSlot is null)
            return;

        if (args.Slot.ContainerSlot.ContainedEntity is not null)
            return;

        if (!HasComp<BallisticAmmoProviderComponent>(args.Item))
            return;

        var popup = Loc.GetString(ent.Comp.Popup, ("mag", args.Item), ("gun", ent.Owner));

        _popup.PopupClient(popup, ent.Owner, args.User);
    }
}
