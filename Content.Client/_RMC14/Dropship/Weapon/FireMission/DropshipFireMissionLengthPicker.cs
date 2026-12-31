using Robust.Client.UserInterface.Controls;

namespace Content.Client._RMC14.Dropship.Weapon.FireMission;

public sealed class DropshipFireMissionLengthPicker : OptionButton
{
    public DropshipFireMissionLengthPicker()
    {
        PrefixMargin = false;
        DropshipWeaponsStyle.StyleScreenButton(this);

        foreach (var child in Children)
        {
            child.Modulate = DropshipWeaponsStyle.Green;
        }
    }

    public void SetLengths(int maxSteps, int? lengthTiles = null)
    {
        if (ItemCount != maxSteps)
        {
            Clear();
            for (var length = 1; length <= maxSteps; length++)
            {
                AddItem(Loc.GetString("rmc-dropship-firemission-distance", ("count", length)), length);
            }

            SelectId(lengthTiles ?? maxSteps);
        }
        else if (lengthTiles is { } selected && selected != SelectedId)
            SelectId(selected);
    }

    public override void ButtonOverride(Button button)
    {
        var id = GetItemId(ItemCount - 1);
        DropshipWeaponsStyle.StyleScreenButton(button);
        button.OnVisibilityChanged += _ =>
        {
            if (button.VisibleInTree)
                DropshipWeaponsStyle.UpdateScreenButton(button, SelectedId == id);
        };
    }
}
