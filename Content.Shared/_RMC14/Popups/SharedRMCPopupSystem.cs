using Content.Shared._RMC14.Stealth;
using Content.Shared.Popups;

namespace Content.Shared._RMC14.Popups;

public abstract partial class SharedRMCPopupSystem : EntitySystem
{
    [Dependency] protected SharedPopupSystem Popup = default!;

    /// <summary>
    ///     scrolls up over the targets own mob and everyone else gets the normal popup
    /// </summary>
    /// <param name="user">who predicts this or null if only the server runs it</param>
    public void PopupPredictedDeluxe(
        string? selfMessage,
        string? othersMessage,
        EntityUid target,
        EntityUid? user,
        PopupType type = PopupType.Small)
    {
        PopupSelfDeluxe(selfMessage, target, user, type);
        Popup.PopupPredicted(null, othersMessage, target, target, type);
    }

    /// <summary>
    ///     scrolls up over the target for everyone who can see them
    /// </summary>
    /// <param name="user">who predicts this or null if only the server runs it</param>
    public void PopupEveryoneDeluxe(
        string? selfMessage,
        string? othersMessage,
        EntityUid target,
        EntityUid? user,
        PopupType type = PopupType.Small)
    {
        PopupSelfDeluxe(selfMessage, target, user, type);
        ShowOthers(othersMessage, target, user, type);
    }

    /// <summary>
    ///     scrolls up over the targets own mob and nobody else sees anything
    /// </summary>
    public void PopupSelfDeluxe(
        string? message,
        EntityUid target,
        EntityUid? user,
        PopupType type = PopupType.Small)
    {
        ShowTarget(message, target, user, type, cursor: false);
    }

    /// <summary>
    ///     scrolls up from the targets mouse and nobody else sees anything
    /// </summary>
    public void PopupCursorDeluxe(
        string? message,
        EntityUid target,
        EntityUid? user,
        PopupType type = PopupType.Small)
    {
        ShowTarget(message, target, user, type, cursor: true);
    }

    protected abstract void ShowTarget(
        string? message,
        EntityUid target,
        EntityUid? user,
        PopupType type,
        bool cursor);

    protected abstract void ShowOthers(string? message, EntityUid target, EntityUid? user, PopupType type);

    public bool ShouldPopup(EntityUid recipient)
    {
        // Don't show popups to others while invisible.
        return !HasComp<EntityActiveInvisibleComponent>(recipient);
    }
}
