using Content.Shared._RMC14.Dropship.Weapon;

namespace Content.Client._RMC14.Dropship.Weapon.FireMission;

public sealed class WeaponDisplayInfo
{
    public string Name { get; set; } = "";
    public int Ammo { get; set; }
    public int MaxAmmo { get; set; }
    public int AmmoConsumption { get; set; }
    public int? FireDelay { get; set; }
    public List<WeaponOffsetData> Offsets { get; set; } = [];

    public int? GetOffset(int step)
    {
        foreach (var shot in Offsets)
        {
            if (shot.Step == step)
                return shot.Offset;
        }

        return null;
    }
}
