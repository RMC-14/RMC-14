using System.Collections.Generic;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Examine;
using Content.Shared.Humanoid;

namespace Content.Shared._RMC14.Vehicle;

public sealed partial class VehicleSystem
{
    private void OnVehicleEnterExamined(Entity<VehicleEnterComponent> ent, ref ExaminedEvent args)
    {
        if (_net.IsClient || !HasComp<XenoComponent>(args.Examiner))
            return;

        if (!TryGetInteriorOccupantCounts(ent.Owner, out var hosts, out _) || hosts <= 0)
            return;

        args.PushMarkup($"You can sense approximately {hosts} host{(hosts == 1 ? "" : "s")} inside.");
    }

    public bool TryGetInteriorOccupantCounts(EntityUid vehicle, out int humans, out int xenos)
    {
        humans = 0;
        xenos = 0;

        if (!HasComp<VehicleEnterComponent>(vehicle))
            return false;

        if (!TryComp(vehicle, out VehicleInteriorComponent? interior))
            return true;

        PruneTrackedOccupants(vehicle, interior);
        humans = CountLivingHumanoids(interior.Passengers);
        xenos = CountLivingOccupants(interior.Xenos);
        return true;
    }

    private int CountLivingHumanoids(HashSet<EntityUid> occupants)
    {
        var count = 0;
        foreach (var occupant in occupants)
        {
            if (!_mobState.IsDead(occupant) && HasComp<HumanoidAppearanceComponent>(occupant))
                count++;
        }

        return count;
    }
}
