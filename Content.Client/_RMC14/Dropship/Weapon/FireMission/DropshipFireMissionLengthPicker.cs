using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._RMC14.Dropship.Weapon.FireMission;

public sealed class DropshipFireMissionLengthPicker : OptionButton
{
    private static readonly Color Green = Color.FromHex("#00FF36");
    private static readonly Color Background = Color.FromHex("#001908");
    private static readonly Color Border = Color.FromHex("#007427");

    public DropshipFireMissionLengthPicker()
    {
        PrefixMargin = false;
        StyleButton(this);
        foreach (var child in Children)
        {
            child.Modulate = Green;
        }
    }

    public void SetLengths(int maxSteps, int? lengthTiles = null)
    {
        if (ItemCount != maxSteps)
        {
            Clear();
            for (var length = 1; length <= maxSteps; length++)
                AddItem(Loc.GetString("rmc-dropship-firemission-distance", ("count", length)), length);

            SelectId(lengthTiles ?? maxSteps);
        }
        else if (lengthTiles is { } selected && selected != SelectedId)
            SelectId(selected);
    }

    public override void ButtonOverride(Button button)
    {
        var id = GetItemId(ItemCount - 1);
        var box = StyleButton(button);
        button.OnVisibilityChanged += _ =>
        {
            var selected = SelectedId == id;
            box.BackgroundColor = selected ? Green : Background;
            button.Label.FontColorOverride = selected ? Color.Black : Green;
        };
    }

    private static StyleBoxFlat StyleButton(ContainerButton button)
    {
        var box = new StyleBoxFlat
        {
            BackgroundColor = Background,
            BorderColor = Border,
            BorderThickness = new Thickness(1),
            ContentMarginLeftOverride = 8,
            ContentMarginRightOverride = 8,
            ContentMarginTopOverride = 3,
            ContentMarginBottomOverride = 3,
        };

        button.ModulateSelfOverride = Color.White;
        button.StyleBoxOverride = box;
        button.OnMouseEntered += _ => box.BorderColor = Green;
        button.OnMouseExited += _ => box.BorderColor = Border;
        return box;
    }
}
