using System.Linq;
using Content.Server.Ghost;
using Content.Shared._RMC14.Armor;
using Content.Shared.Clothing;
using Content.Shared.GameTicking;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._RMC14.Ghost;

public sealed partial class RMCObserverAppearanceSystem : EntitySystem
{
    [Dependency] private CMArmorSystem _armor = default!;
    [Dependency] private GhostSystem _ghost = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    public EntityUid? SpawnProfileGhost(Entity<MindComponent?> mind, ICommonSession player, HumanoidCharacterProfile profile)
    {
        // have to build it then throw it away
        var preview = SpawnProfilePreview(player, profile);
        var ghost = _ghost.SpawnGhost(mind, appearanceSource: preview);

        if (preview != null)
            Del(preview.Value);

        return ghost;
    }

    private EntityUid? SpawnProfilePreview(ICommonSession player, HumanoidCharacterProfile profile)
    {
        var job = GetPreferredJob(profile);

        // xenos non humanoid
        if (job?.JobPreviewEntity is { } previewEntity)
            return Spawn(previewEntity, MapCoordinates.Nullspace);

        if (job?.JobEntity != null)
            return null;

        if (!_prototype.TryIndex<SpeciesPrototype>(profile.Species, out var species) &&
            !_prototype.TryIndex(SharedHumanoidAppearanceSystem.DefaultSpecies, out species))
        {
            return null;
        }

        var doll = Spawn(species.DollPrototype, MapCoordinates.Nullspace);
        _humanoid.LoadProfile(doll, profile);

        if (job != null)
            EquipJobClothes(doll, player, profile, job);

        return doll;
    }

    private JobPrototype? GetPreferredJob(HumanoidCharacterProfile profile)
    {
        var highPriorityJob = profile.JobPriorities.FirstOrDefault(p => p.Value == JobPriority.High).Key;
        if (highPriorityJob.Id != null && _prototype.TryIndex(highPriorityJob, out var job))
            return job;

        return _prototype.TryIndex(SharedGameTicker.FallbackOverflowJob, out job) ? job : null;
    }

    private void EquipJobClothes(EntityUid doll, ICommonSession player, HumanoidCharacterProfile profile, JobPrototype job)
    {
        if (!_inventory.TryGetSlots(doll, out var slots))
            return;

        _prototype.TryIndex(job.StartingGear, out var gear);
        _prototype.TryIndex(job.DummyStartingGear, out var dummyGear);

        foreach (var slot in slots)
        {
            var itemType = gear == null ? string.Empty : ((IEquipmentLoadout) gear).GetGear(slot.Name);
            if (itemType == string.Empty && dummyGear != null)
                itemType = ((IEquipmentLoadout) dummyGear).GetGear(slot.Name);

            if (itemType != string.Empty)
                EquipPreviewItem(doll, itemType, slot.Name, profile);
        }

        var roleLoadoutId = LoadoutSystem.GetJobPrototype(job.ID);
        if (!_prototype.HasIndex<RoleLoadoutPrototype>(roleLoadoutId))
            return;

        var roleLoadout = profile.GetLoadoutOrDefault(roleLoadoutId, player, profile.Species, EntityManager, _prototype);
        foreach (var group in roleLoadout.SelectedLoadouts.Values)
        {
            foreach (var selected in group)
            {
                if (!_prototype.TryIndex(selected.Prototype, out var loadout) || loadout.ComponentsAdd)
                    continue;

                if (_prototype.TryIndex(loadout.StartingGear, out var loadoutGear))
                    EquipEmptySlots(doll, slots, loadoutGear, profile);

                EquipEmptySlots(doll, slots, loadout, profile);
            }
        }
    }

    private void EquipEmptySlots(EntityUid doll, SlotDefinition[] slots, IEquipmentLoadout gear, HumanoidCharacterProfile profile)
    {
        foreach (var slot in slots)
        {
            var itemType = gear.GetGear(slot.Name);
            if (itemType == string.Empty || _inventory.TryGetSlotEntity(doll, slot.Name, out _))
                continue;

            EquipPreviewItem(doll, itemType, slot.Name, profile);
        }
    }

    private void EquipPreviewItem(EntityUid doll, EntProtoId itemType, string slot, HumanoidCharacterProfile profile)
    {
        var item = Spawn(itemType, MapCoordinates.Nullspace);

        if (TryComp(item, out RMCArmorVariantComponent? variant))
        {
            var variantType = _armor.GetArmorVariant((item, variant), profile.ArmorPreference);
            Del(item);
            item = Spawn(variantType, MapCoordinates.Nullspace);
        }

        if (!_inventory.TryEquip(doll, item, slot, silent: true, force: true))
            Del(item);
    }
}
