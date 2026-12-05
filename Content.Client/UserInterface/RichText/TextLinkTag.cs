using System.Diagnostics.CodeAnalysis;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Content.Client.UserInterface.Controls;
using Content.Shared.Chat;
using Robust.Client.ResourceManagement;

namespace Content.Client.UserInterface.RichText;

/// <summary>
/// Markup tag handler for <c>[textlink="LinkText"]</c> nodes. Renders a link
/// <see cref="TextLinkLabel"/> in rich text, covering two link types:
/// <list type="bullet">
/// <item><description>link="GuideEntryPrototypeID" — a plain link.</description></item>
/// <item><description>entity="NetEntity" — an entity link.</description></item>
/// </list>
/// Optional parameters:
/// <list type="bullet">
/// <item><description>color="HexColor" — color override.</description></item>
/// <item><description>entitynamecolor="Bool" — entity links only; opt into using the entity's name color.</description></item>
/// </list>
/// </summary>
[UsedImplicitly]
public sealed partial class TextLinkTag : IMarkupTagHandler
{
    [Dependency] private readonly IEntityManager _entity = default!;
    [Dependency] private readonly IUserInterfaceManager _ui = default!;
    [Dependency] private readonly IResourceCache _cache = default!;
    [Dependency] private readonly IPrototypeManager _prototype = default!;

    public string Name => "textlink";
    public static Color DefaultLinkColor => Color.CornflowerBlue;
    private const string EntityAttributeName = "entity";
    private const string LinkAttributeName = "link";
    private const string ColorOverrideAttributeName = "color"; // DefaultLinkColor override
    private const string UseEntityNameColorAttributeName = "entitynamecolor"; // entity links only: opt into per-entity name coloring
    private const string FontAttributeName = "font"; // RMC14 entity links only: font prototype, defaults to bold
    private const string FullNameAttributeName = "fullname"; // RMC14 entity links only: name for name color when some link is split by chat highlights

    private delegate bool TryResolveLink(MarkupNode node, out LinkData data);
    private readonly (string AttributeName, TryResolveLink Resolver)[] _resolvers; // for parsing link to correct resolver
    /// <summary>
    /// Resolved Link Data, LinkString and LinkEntity should not be populated at the same time
    /// </summary>
    private readonly record struct LinkData(string? LinkString, NetEntity? LinkEntity, Color? Color);

    public TextLinkTag()
    {
        _resolvers = new (string, TryResolveLink)[]
        {
            (EntityAttributeName, TryResolveEntityLink),
            (LinkAttributeName, TryResolvePlainLink),
        };
    }

    /// <summary>
    ///  Takes a TextLink <see cref="MarkupNode"/>, parses it and creates a TextLink <see cref="Label"/>.
    /// Fails if it cannot parse link content, or if the resolver cannot create valid <see cref="LinkData"/>.
    /// </summary>
    public bool TryCreateControl(MarkupNode node, [NotNullWhen(true)] out Control? control)
    {
        control = null;
        LinkData linkData = default;

        var linkTypeResolved = false;

        if (!node.Value.TryGetString(out var text))
        {
            return false;
        }

        foreach (var (attrname, resolver) in _resolvers)
        {
            if (!node.Attributes.ContainsKey(attrname))
                continue;

            if (!resolver(node, out linkData))
            {
                return false;
            }

            linkTypeResolved = true;
            break;
        }

        if (!linkTypeResolved)
        {
            return false;
        }

        // RMC14 resolver supplied color > color= > default
        var linkColor = linkData.Color ?? ResolveColorOverride(node) ?? DefaultLinkColor;
        var linkLabel = new TextLinkLabel() { Text = text, LinkString = linkData.LinkString, LinkEntity = linkData.LinkEntity, LinkColor = linkColor };

        // RMC14
        if (linkData.LinkEntity is not null)
        {
            var font = node.Attributes.TryGetValue(FontAttributeName, out var fontParam) &&
                       fontParam.TryGetString(out var fontId)
                ? fontId
                : BoldTag.BoldFont;

            linkLabel.FontOverride = FontTag.CreateFont(new Stack<Font>(), node, _cache, _prototype, font);
        }

        // Must be runnable from a pre-connected context!
        linkLabel.UpdateLabelProperties(_entity.SystemOrNull<SharedChatSystem>()); // RMC14

        control = linkLabel;
        return true;
    }

    private static Color? ResolveColorOverride(MarkupNode node)
    {
        if (!node.Attributes.TryGetValue(ColorOverrideAttributeName, out var colorParam) ||
            !colorParam.TryGetString(out var colorStr))
        {
            return null;
        }

        return Color.TryFromHex(colorStr);
    }
}

/// <summary>
/// Implement on a control to receive clicks on nested [textlink link=] nodes.
/// </summary>
public interface ILinkClickHandler
{
    public void HandleClick(string link);
}

/// <summary>
/// Implement on a control to receive clicks on nested [textlink entity=] nodes.
/// </summary>
public interface IEntityLinkClickHandler
{
    public void HandleClick(NetEntity netEntity);
}
