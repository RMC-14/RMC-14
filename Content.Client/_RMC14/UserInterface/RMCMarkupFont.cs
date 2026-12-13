using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.RichText;
using Robust.Shared.Utility;

namespace Content.Client._RMC14.UserInterface;

internal static class RMCMarkupFont
{
    // Use the registered font handler so standalone controls respect the same font overrides and sizing as rich text.
    public static Font ResolveFont(this MarkupTagManager tags, Control owner, MarkupNode fontTag, Font? baseFont = null)
    {
        var context = new MarkupDrawingContext(owner);
        if (baseFont != null)
            context.Font.Push(baseFont);

        tags.GetMarkupTagHandler("font")!.PushDrawContext(fontTag, context);
        return context.Font.Peek();
    }
}
