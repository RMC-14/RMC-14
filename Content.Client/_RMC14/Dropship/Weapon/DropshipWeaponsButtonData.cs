using Robust.Client.UserInterface.Controls;

namespace Content.Client._RMC14.Dropship.Weapon;

public readonly record struct DropshipWeaponsButtonData(
    string Text,
    Action<BaseButton.ButtonEventArgs> OnPressed,
    NetEntity? Entity = null,
    string? Detail = null,
    string? ToolTip = null,
    bool Selected = false,
    bool Disabled = false,
    int? MissionId = null,
    Color? DetailColor = null,
    string? ActionId = null,
    Action? OnRightClick = null
);
