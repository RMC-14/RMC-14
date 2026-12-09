using Content.Shared._RMC14.Body.Limbs;
using Content.Shared._RMC14.Body.Zones;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._RMC14.Body.Bones;

// putting splints on and taking them off and the hits that pull them apart
// TODO RMC14 splints show up on the mob
// TODO RMC14 cutting into a splinted limb for surgery pulls the splint apart and a nanosplint has to come off first
public sealed partial class RMCBonesSystem
{
    private void InitializeSplints()
    {
        SubscribeLocalEvent<RMCSplintComponent, UseInHandEvent>(OnSplintUseInHand);
        SubscribeLocalEvent<RMCSplintComponent, AfterInteractEvent>(OnSplintAfterInteract);
        SubscribeLocalEvent<RMCSplintComponent, RMCSplintDoAfterEvent>(OnSplintDoAfter);

        SubscribeLocalEvent<RMCBonesComponent, GetVerbsEvent<Verb>>(OnGetSplintVerbs);
        SubscribeLocalEvent<RMCBonesComponent, RMCSplintRemoveDoAfterEvent>(OnSplintRemoveDoAfter);
    }

    private void OnSplintUseInHand(Entity<RMCSplintComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryStartSplint(ent, args.User, args.User);
    }

    private void OnSplintAfterInteract(Entity<RMCSplintComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        args.Handled = TryStartSplint(ent, args.User, target);
    }

    private void OnSplintDoAfter(Entity<RMCSplintComponent> ent, ref RMCSplintDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled || args.Target is not { } target)
            return;

        args.Handled = true;
        var user = args.User;
        if (!CanSplint(user, target, args.Zone) ||
            !_stacks.Use(ent, 1) ||
            !_limbHealth.AddLimbFlags(target, args.Zone, ent.Comp.Flags))
        {
            return;
        }

        // TODO RMC14 a splint eases the pain of a broken bone but hurts on a limb that isnt broken
        _audio.PlayPredicted(ent.Comp.Sound, user, user);
        PopupSplint(user, target, "rmc-splint-finish", args.Zone, true);
    }

    // an entry for each splinted limb so its clear which splint comes off plus one for all of them when theres more than one
    private void OnGetSplintVerbs(Entity<RMCBonesComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanAccess || !args.CanInteract || args.Hands == null || HasComp<XenoComponent>(args.User))
            return;

        _limbHealth.GetLimbsWithFlags(ent.Owner, RMCLimbFlags.Splinted, _splinted);
        if (_splinted.Count == 0)
            return;

        var user = args.User;
        foreach (var zone in _splinted)
        {
            var nano = _limbHealth.HasLimbFlags(ent.Owner, zone, RMCLimbFlags.Nanosplinted);
            args.Verbs.Add(new Verb
            {
                Text = Loc.GetString("rmc-splint-remove-verb-limb", ("limb", LimbName(zone)), ("nano", nano)),
                Category = RemoveSplintCategory,
                Act = () => TryStartRemoveSplints(ent, user, zone),
            });
        }

        if (_splinted.Count < 2)
            return;

        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("rmc-splint-remove-verb-all"),
            Category = RemoveSplintCategory,
            Act = () => TryStartRemoveSplints(ent, user, null),
            Priority = -1,
        });
    }

    private void OnSplintRemoveDoAfter(Entity<RMCBonesComponent> ent, ref RMCSplintRemoveDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        args.Handled = true;
        var user = args.User;
        GetSplintsToRemove(ent, user, args.Zone, _splinted, out _);

        var splints = 0;
        var nanosplints = 0;
        for (var i = _splinted.Count - 1; i >= 0; i--)
        {
            var zone = _splinted[i];
            var nano = _limbHealth.HasLimbFlags(ent.Owner, zone, RMCLimbFlags.Nanosplinted);
            if (!_limbHealth.RemoveLimbFlags(ent.Owner, zone, RMCLimbFlags.Splinted))
            {
                _splinted.RemoveAt(i);
                continue;
            }

            if (nano)
                nanosplints++;
            else
                splints++;
        }

        if (_splinted.Count == 0)
        {
            _popup.PopupClient(Loc.GetString("rmc-splint-remove-gone"), ent, user, PopupType.SmallCaution);
            return;
        }

        // TODO RMC14 the pain of a broken bone comes back once its splint is off
        PopupSplint(user, ent, args.Zone == null ? "rmc-splint-remove-all-finish" : "rmc-splint-remove-finish", args.Zone, true);

        if (_net.IsClient)
            return;

        if (user != ent.Owner)
            _adminLog.Add(LogType.Stripping, LogImpact.Low, $"{ToPrettyString(user):actor} took the splints off {ToPrettyString(ent):target}'s {string.Join(", ", _splinted)}");

        GiveBackSplints(user, ent.Comp.SplintItem, splints);
        GiveBackSplints(user, ent.Comp.NanosplintItem, nanosplints);
    }

    // a hard enough hit can pull a splint apart but a nanosplint holds
    private void RollSplintBreak(Entity<RMCBonesComponent> ent, Entity<RMCLimbHealthComponent?> limbs, RMCTargetZone zone, FixedPoint2 brute)
    {
        if (brute <= ent.Comp.SplintBreakMinBrute)
            return;

        var flags = _limbHealth.GetLimb(limbs, zone).Flags;
        if (!flags.HasFlag(RMCLimbFlags.Splinted) || flags.HasFlag(RMCLimbFlags.Nanosplinted))
            return;

        var chance = ent.Comp.SplintBreakChance + brute.Float() * ent.Comp.SplintBreakChancePerBrute;
        if (_random.Prob(Math.Min(1f, chance)))
            TryBreakSplint(ent.AsNullable(), zone);
    }

    private bool TryStartSplint(Entity<RMCSplintComponent> ent, EntityUid user, EntityUid target)
    {
        if (!HasComp<RMCLimbHealthComponent>(target))
            return false;

        var zone = _targetZone.GetZone(user).ToDamageZone();
        if (!CanSplint(user, target, zone))
            return true;

        var delay = user == target ? ent.Comp.SelfDelay : ent.Comp.Delay;
        delay *= _skills.GetSkillDelayMultiplier(user, MedicalSkill);
        if (TryStartSplintDoAfter(user, delay, new RMCSplintDoAfterEvent(zone), ent, target, ent))
            PopupSplint(user, target, "rmc-splint-start", zone, false);

        return true;
    }

    // tells the user whatever is stopping the splint going on
    private bool CanSplint(EntityUid user, EntityUid target, RMCTargetZone zone)
    {
        var self = user == target;
        var limb = LimbName(zone);
        var targetName = Identity.Entity(target, EntityManager);
        string? reason = null;
        if (!HasComp<RMCBonesComponent>(target))
            reason = Loc.GetString("rmc-splint-robotic");
        else if (!_limbHealth.TryGetDefinition(target, zone, out _) || _limbHealth.IsMissing(target, zone))
            reason = Loc.GetString("rmc-splint-missing", ("self", self), ("target", targetName), ("limb", limb));
        else if (_limbHealth.HasLimbFlags(target, zone, RMCLimbFlags.Splinted))
            reason = Loc.GetString("rmc-splint-already", ("self", self), ("target", targetName), ("limb", limb));
        else if (self && IsUsingHand(user, zone))
            reason = Loc.GetString("rmc-splint-using-hand", ("limb", limb));

        if (reason == null)
            return true;

        _popup.PopupClient(reason, target, user, PopupType.SmallCaution);
        return false;
    }

    private void TryStartRemoveSplints(Entity<RMCBonesComponent> ent, EntityUid user, RMCTargetZone? zone)
    {
        if (_hands.GetActiveHand(user) == null)
        {
            _popup.PopupClient(Loc.GetString("rmc-splint-remove-no-hand"), ent, user, PopupType.SmallCaution);
            return;
        }

        GetSplintsToRemove(ent, user, zone, _splinted, out var usingHand);
        if (_splinted.Count == 0)
        {
            var reason = usingHand is { } hand
                ? Loc.GetString("rmc-splint-remove-other-hand", ("limb", LimbName(hand)))
                : Loc.GetString("rmc-splint-remove-none");

            _popup.PopupClient(reason, ent, user, PopupType.SmallCaution);
            return;
        }

        var delay = ent.Comp.SplintRemoveDelay * _skills.GetSkillDelayMultiplier(user, MedicalSkill);
        if (TryStartSplintDoAfter(user, delay, new RMCSplintRemoveDoAfterEvent(zone), ent, ent))
            PopupSplint(user, ent, zone == null ? "rmc-splint-remove-all-start" : "rmc-splint-remove-start", zone, false);
    }

    // the limbs whose splints come off but your own arm and hand on the side of the hand youre using stay on
    private void GetSplintsToRemove(
        Entity<RMCBonesComponent> ent,
        EntityUid user,
        RMCTargetZone? zone,
        List<RMCTargetZone> splints,
        out RMCTargetZone? usingHand)
    {
        usingHand = null;
        if (zone == null)
        {
            _limbHealth.GetLimbsWithFlags(ent.Owner, RMCLimbFlags.Splinted, splints);
        }
        else
        {
            splints.Clear();
            if (_limbHealth.HasLimbFlags(ent.Owner, zone.Value, RMCLimbFlags.Splinted))
                splints.Add(zone.Value.ToDamageZone());
        }

        if (user != ent.Owner)
            return;

        for (var i = splints.Count - 1; i >= 0; i--)
        {
            if (!IsUsingHand(user, splints[i]))
                continue;

            usingHand = splints[i];
            splints.RemoveAt(i);
        }
    }

    // the hand doing the work cant reach its own arm
    private bool IsUsingHand(EntityUid user, RMCTargetZone zone)
    {
        return _hands.GetActiveHand(user) is { } handId &&
               _hands.TryGetHand(user, handId, out var hand) &&
               GetHandZones(hand.Value.Location) is { } zones &&
               (zone == zones.Arm || zone == zones.Hand);
    }

    // putting splints on and taking them off both stop if either of you moves or the hand changes
    private bool TryStartSplintDoAfter(
        EntityUid user,
        TimeSpan delay,
        DoAfterEvent ev,
        EntityUid eventTarget,
        EntityUid target,
        EntityUid? used = null)
    {
        var doAfter = new DoAfterArgs(EntityManager, user, delay, ev, eventTarget, target, used)
        {
            BreakOnMove = true,
            BreakOnHandChange = true,
            NeedHand = true,
            CancelDuplicate = true,
            DuplicateCondition = DuplicateConditions.SameEvent,
            TargetEffect = BusyEffect,
            MovementThreshold = 0.5f,
        };

        return _doAfter.TryStartDoAfter(doAfter);
    }

    // the user and the patient each get their own line and anyone else nearby gets the others line,
    // someone doing it to themselves only gets the self line
    private void PopupSplint(EntityUid user, EntityUid target, string prefix, RMCTargetZone? zone, bool others)
    {
        var limb = zone is { } limbZone ? LimbName(limbZone) : string.Empty;
        var userName = Identity.Entity(user, EntityManager);
        var targetName = Identity.Entity(target, EntityManager);
        if (user == target)
        {
            _popup.PopupClient(Loc.GetString($"{prefix}-self", ("limb", limb)), user, user);
        }
        else
        {
            _popup.PopupClient(Loc.GetString($"{prefix}-user", ("target", targetName), ("limb", limb)), target, user);
            _popup.PopupEntity(Loc.GetString($"{prefix}-target", ("user", userName), ("limb", limb)), target, target, PopupType.Medium);
        }

        if (!others)
            return;

        var filter = Filter.PvsExcept(user).RemoveWhereAttachedEntity(e => e == target);
        _popup.PopupEntity(Loc.GetString($"{prefix}-others",
                ("user", userName),
                ("target", targetName),
                ("limb", limb),
                ("self", user == target)),
            user,
            filter,
            true);
    }

    // splints that come off go in your hands or on the floor if theyre full
    private void GiveBackSplints(EntityUid user, EntProtoId<RMCSplintComponent> item, int count)
    {
        var max = Math.Max(1, _stacks.GetMaxCount(item));
        while (count > 0)
        {
            var amount = Math.Min(count, max);
            count -= amount;

            var stack = SpawnNextToOrDrop(item, user);
            _stacks.SetCount(stack, amount);
            _stacks.TryMergeToHands(stack, user);
        }
    }

    /// <summary>
    ///     pulls the splint on a limb apart like a hard hit does,
    ///     gives false when the limb has no splint or a nanosplint that wont come apart
    /// </summary>
    public bool TryBreakSplint(Entity<RMCBonesComponent?> ent, RMCTargetZone zone)
    {
        if (_net.IsClient || !Resolve(ent, ref ent.Comp, false))
            return false;

        zone = zone.ToDamageZone();
        if (_limbHealth.HasLimbFlags(ent.Owner, zone, RMCLimbFlags.Nanosplinted) ||
            !_limbHealth.RemoveLimbFlags(ent.Owner, zone, RMCLimbFlags.Splinted))
        {
            return false;
        }

        // TODO RMC14 the splint coming apart hurts
        _audio.PlayPvs(ent.Comp.SplintBreakSound, ent);
        _popup.PopupEntity(Loc.GetString("rmc-splint-break", ("limb", LimbName(zone))), ent, ent, PopupType.LargeCaution);
        return true;
    }
}
