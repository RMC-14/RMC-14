using Content.Shared._RMC14.Vehicle;
using Content.Shared.DoAfter;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.MotionDetector;

public sealed partial class MotionDetectorSystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private VehicleSystem _vehicle = default!;

    private static readonly TimeSpan VehicleScanDelay = TimeSpan.FromSeconds(3);

    private void InitializeVehicle()
    {
        SubscribeLocalEvent<MotionDetectorComponent, AfterInteractEvent>(OnMotionDetectorAfterInteract);
        SubscribeLocalEvent<MotionDetectorComponent, MotionDetectorVehicleScanDoAfterEvent>(OnMotionDetectorVehicleScanDoAfter);
    }

    private void OnMotionDetectorAfterInteract(Entity<MotionDetectorComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } vehicle)
            return;

        if (!HasComp<VehicleEnterComponent>(vehicle))
            return;

        args.Handled = true;
        var user = args.User;

        if (!ent.Comp.Enabled)
        {
            _popup.PopupClient($"The {Name(ent)} must be activated in order to scan the {Name(vehicle)}'s interior.", user, user, PopupType.SmallCaution);
            return;
        }

        var doAfter = new DoAfterArgs(EntityManager, user, VehicleScanDelay, new MotionDetectorVehicleScanDoAfterEvent(), ent, vehicle, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
            DistanceThreshold = 2f,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return;

        _popup.PopupClient($"You start recalibrating the {Name(ent)} to scan the {Name(vehicle)}'s interior for signatures.", user, user);

        if (_net.IsClient)
            return;

        foreach (var session in Filter.PvsExcept(user).Recipients)
        {
            if (session.AttachedEntity is not { } recipient)
                continue;

            var userName = Identity.Name(user, EntityManager, recipient);
            _popup.PopupEntity($"{userName} fumbles with the {Name(ent)} aimed at the {Name(vehicle)}.", user, recipient);
        }
    }

    private void OnMotionDetectorVehicleScanDoAfter(Entity<MotionDetectorComponent> ent, ref MotionDetectorVehicleScanDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } vehicle)
            return;

        args.Handled = true;

        if (_net.IsClient)
            return;

        var user = args.User;
        if (!_vehicle.TryGetInteriorOccupantCounts(vehicle, out var humans, out var xenos))
            return;

        if (humans <= 0 && xenos <= 0)
        {
            _audio.PlayPvs(ent.Comp.ScanEmptySound, user);
            _popup.PopupEntity($"The {Name(ent)} can't pick up any signatures, so the vehicle should be empty. In theory.", user, user, PopupType.SmallCaution);
            return;
        }

        var time = _timing.CurTime;
        ent.Comp.Blips.Clear();
        ent.Comp.Blips.Add(new Blip(_transform.GetMapCoordinates(vehicle), false));
        ent.Comp.LastScan = time;
        ent.Comp.NextScanAt = time + GetRefreshRate(ent);
        Dirty(ent);

        var humanText = humans > 0 ? $"approximately {humans} signatures" : "no signatures";
        var xenoText = xenos > 0 ? $" and about {xenos} abnormal signatures" : "";
        _audio.PlayPvs(ent.Comp.ScanSound, user);
        _popup.PopupEntity($"The {Name(ent)} shows {humanText} of unknown affiliation{xenoText} inside of the {Name(vehicle)}.", user, user);
    }
}

[Serializable, NetSerializable]
public sealed partial class MotionDetectorVehicleScanDoAfterEvent : SimpleDoAfterEvent;
