// ReSharper disable CheckNamespace

using System.Numerics;

namespace Content.Client.UserInterface.Controls;

public sealed partial class TextLinkLabel
{
    public string? LinkGroup { get; set; }

    private void InitializeRMC()
    {
        ReservesSpace = true;
        OnMouseEntered += _ => OnGroupHoverChanged(true);
        OnMouseExited += _ => OnGroupHoverChanged(false);
    }

    protected override Vector2 MeasureCore(Vector2 availableSize)
    {
        return base.MeasureCore(new Vector2(float.PositiveInfinity, availableSize.Y));
    }

    private void OnGroupHoverChanged(bool hovering)
    {
        if (LinkGroup == null || Parent == null)
            return;

        foreach (var child in Parent.Children)
        {
            if (child != this && child is TextLinkLabel label && label.LinkGroup == LinkGroup)
                label.OnHoverChanged(hovering);
        }
    }
}
