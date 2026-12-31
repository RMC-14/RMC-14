namespace Content.Shared._RMC14.Weapons.Ranged.Ammo;

/// <summary>
/// Does a popup whenever a magazine doesn't fit into a gun
/// </summary>
[RegisterComponent]
public sealed partial class PopupOnMagInsertFailComponent : Component
{
    [DataField]
    public LocId Popup = "rmc-mag-insert-fail";
}
