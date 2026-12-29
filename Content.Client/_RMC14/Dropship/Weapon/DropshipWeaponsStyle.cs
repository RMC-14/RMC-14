using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._RMC14.Dropship.Weapon;

internal static class DropshipWeaponsStyle
{
    public static readonly Color Green = Color.FromHex("#00E94E");
    public static readonly Color BodyText = Color.FromHex("#00C82A");
    public static readonly Color Secondary = Color.FromHex("#00B83E");
    public static readonly Color Outline = Color.FromHex("#007427");
    public static readonly Color OffsetBorder = Color.FromHex("#004916");
    public static readonly Color Hover = Color.FromHex("#00FF55");
    public static readonly Color ScreenBackground = Color.FromHex("#001908");
    public static readonly Color Panel = Color.FromHex("#062D16");
    public static readonly Color KeyBorder = Color.FromHex("#00FF36");
    public static readonly Color KeyFace = Color.FromHex("#222222");
    public static readonly Color KeyDisabledText = Color.FromHex("#A0A0A0");
    public static readonly Color KeyHover = Color.FromHex("#004517");
    public static readonly Color Warning = Color.FromHex("#FFD483");
    public static readonly Color Blocked = Color.FromHex("#FF5555");

    public static void StyleScreenButton(ContainerButton button)
    {
        var box = new StyleBoxFlat
        {
            BackgroundColor = ScreenBackground,
            BorderColor = Outline,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 8,
            ContentMarginRightOverride = 8,
            ContentMarginTopOverride = 4,
            ContentMarginBottomOverride = 4,
        };

        button.ModulateSelfOverride = Color.White;
        button.StyleBoxOverride = box;
        button.OnMouseEntered += _ => box.BorderColor = button.Disabled ? Outline : Hover;
        button.OnMouseExited += _ => box.BorderColor = Outline;
        if (button is Button textButton)
            textButton.Label.FontColorOverride = BodyText;
    }

    public static void UpdateScreenButton(Button button, bool selected = false)
    {
        if (button.StyleBoxOverride is not StyleBoxFlat box)
            return;

        box.BackgroundColor = selected ? Green : ScreenBackground;
        box.BorderColor = !button.Disabled && button.IsHovered ? Hover : Outline;
        button.Label.FontColorOverride = button.Disabled ? Outline : selected ? Color.Black : BodyText;
    }
}
