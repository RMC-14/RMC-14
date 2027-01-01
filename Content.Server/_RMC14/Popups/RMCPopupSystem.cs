using Content.Shared._RMC14.Popups;
using Content.Shared.Popups;
using Robust.Shared.Player;

namespace Content.Server._RMC14.Popups;

public sealed class RMCPopupSystem : SharedRMCPopupSystem
{
    protected override void ShowTarget(
        string? message,
        EntityUid target,
        EntityUid? user,
        PopupType type,
        bool cursor)
    {
        // they already saw it if they predicted it
        if (message == null || target == user)
            return;

        RaiseNetworkEvent(new RMCPopupDeluxeEvent(message, type, cursor), target);
    }

    protected override void ShowOthers(string? message, EntityUid target, EntityUid? user, PopupType type)
    {
        if (message == null || !ShouldPopup(target))
            return;

        var filter = Filter.Pvs(target, entityManager: EntityManager)
            .RemoveWhereAttachedEntity(ent => ent == target || ent == user);
        RaiseNetworkEvent(new RMCPopupDeluxeOthersEvent(message, type, GetNetEntity(target)), filter);
    }
}
