// ReSharper disable CheckNamespace

using Content.Client._RMC14.UserInterface;
using Content.Client.UserInterface.Controls;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Utility;

namespace Content.Client.UserInterface.RichText;

public sealed partial class TextLinkTag
{
    [Dependency] private MarkupTagManager _markupTags = default!;

    private const string FontAttributeName = "font"; // entity links only: font prototype, defaults to bold
    private const string FullNameAttributeName = "fullname"; // entity links only: name for name color when a link is split into words
    private const string GroupAttributeName = "group"; // links split from the same name, hovered together

    private void ApplyRMCAttributes(MarkupNode node, NetEntity? linkEntity, TextLinkLabel linkLabel)
    {
        if (linkEntity != null)
        {
            var font = node.Attributes.TryGetValue(FontAttributeName, out var fontParam) &&
                       fontParam.TryGetString(out var fontId)
                ? fontId
                : BoldTag.BoldFont;

            var fontTag = new MarkupNode("font", new MarkupParameter(font), node.Attributes);
            linkLabel.FontOverride = _markupTags.ResolveFont(linkLabel, fontTag);
        }

        if (node.Attributes.TryGetValue(GroupAttributeName, out var groupParam) &&
            groupParam.TryGetString(out var group))
        {
            linkLabel.LinkGroup = group;
        }
    }
}
