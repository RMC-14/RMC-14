using Robust.Client.UserInterface.Controls;

namespace Content.Client._RMC14.Dropship.Weapon.FireMission;

public sealed class DropshipFireMissionList : BoxContainer
{
    private readonly List<(DropshipWeaponsButton Key, DropshipFireMissionEntry Row)> _entries = new();

    public int PageSize => _entries.Count;
    public float? MinRowHeight { get; set; }

    public void BindKeys(params DropshipWeaponsButton[] keys)
    {
        foreach (var key in keys)
        {
            var row = new DropshipFireMissionEntry();
            if (MinRowHeight is { } height)
                row.MinHeight = height;

            key.BindMissionRow(row);
            _entries.Add((key, row));
            AddChild(row);
        }
    }

    public void SetEntry(int slot, DropshipWeaponsButtonData? data, string name = "", string length = "", string shots = "", (string Text, Color Color)? warning = null)
    {
        var (key, row) = _entries[slot];
        key.SetData(data, row);
        row.Visible = data != null;
        if (data is not { } entry)
            return;

        row.MissionKey.Text = entry.Text;
        row.MissionName.Text = name;
        row.MissionName.FontColorOverride = entry.Selected ? DropshipWeaponsStyle.Green : DropshipWeaponsStyle.BodyText;
        row.Length.Text = length;
        row.Shots.Text = shots;
        row.Warning.Visible = warning != null;
        row.Warning.Text = warning?.Text;
        row.Warning.FontColorOverride = warning?.Color;
    }
}
