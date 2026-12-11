using Content.Client.UserInterface.Systems.Chat;
using Content.Shared._RMC14.Chat;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.RichText;

public sealed partial class TextLinkTag
{
    /// <summary>
    ///entity="<NetEntity>" resolver. Clickable only if the local viewer is
    /// currently allowed to click chat names.
    /// </summary>
    private bool TryResolveEntityLink(MarkupNode node, out LinkData data)
    {
        data = default;

        if (!node.Attributes.TryGetValue(EntityAttributeName, out var entParam) ||
            !entParam.TryGetString(out var entStr))
        {
            return false;
        }

        if (!NetEntity.TryParse(entStr, out var netEntity))
            return false;

        var color = GetLinkColor(node, netEntity);

        data = new LinkData(LinkString: null, LinkEntity: netEntity, Color: color);
        return true;
    }

    /// <summary>
    /// Sets LinkColor if TextLink param and ChatNameColors Cvar allow.
    /// </summary>
    private Color? GetLinkColor(MarkupNode node, NetEntity netEntity)
    {
        if (!node.Attributes.TryGetValue(UseEntityNameColorAttributeName, out var useNameColorParam) ||
            !useNameColorParam.TryGetString(out var useNameColorStr) ||
            !bool.TryParse(useNameColorStr, out var useNameColor) ||
            !useNameColor)
        {
            return null;
        }

        // RMC14 start
        var chatUi = _ui.GetUIController<ChatUIController>();
        if (!chatUi.ChatNameColorsEnabled ||
            !_entity.TryGetEntity(netEntity, out var uid) ||
            !_entity.HasComponent<ActorComponent>(uid))
        {
            return ResolveColorOverride(node) ?? Color.LightGray;
        }

        if (_entity.SystemOrNull<SharedRMCChatSystem>() is { } cmChat &&
            cmChat.TryGetSquadNameColor(uid.Value, out var squadColor))
        {
            return squadColor;
        }

        if (!node.Attributes.TryGetValue(FullNameAttributeName, out var fullNameParam) ||
            !fullNameParam.TryGetString(out var name))
        {
            node.Value.TryGetString(out name);
        }

        return Color.FromHex(chatUi.GetNameColor(FormattedMessage.EscapeText(name ?? string.Empty)));
        // RMC14 ens
    }
}
