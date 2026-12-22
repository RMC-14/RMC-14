using Content.Shared._RMC14.Body.Limbs;
using Content.Shared._RMC14.Body.Organs;
using Content.Shared._RMC14.Body.Zones;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Emote;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Medical.Stasis;
using Content.Shared._RMC14.Movement;
using Content.Shared._RMC14.Stun;
using Content.Shared.Administration.Logs;
using Content.Shared.Buckle;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Standing;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Body.Bones;

public sealed partial class RMCBonesSystem : EntitySystem
{
    [Dependency] private readonly ISharedAdminLogManager _adminLog = default!;
    [Dependency] private readonly SharedAudioSystem _audio = default!;
    [Dependency] private readonly SharedBuckleSystem _buckle = default!;
    [Dependency] private readonly IConfigurationManager _config = default!;
    [Dependency] private readonly SharedDoAfterSystem _doAfter = default!;
    [Dependency] private readonly SharedRMCEmoteSystem _emote = default!;
    [Dependency] private readonly SharedHandsSystem _hands = default!;
    [Dependency] private readonly RMCLimbHealthSystem _limbHealth = default!;
    [Dependency] private readonly MobStateSystem _mobState = default!;
    [Dependency] private readonly MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly RMCOrganSystem _organs = default!;
    [Dependency] private readonly SharedPopupSystem _popup = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SkillsSystem _skills = default!;
    [Dependency] private readonly SharedStackSystem _stacks = default!;
    [Dependency] private readonly StandingStateSystem _standing = default!;
    [Dependency] private readonly SharedStunSystem _stun = default!;
    [Dependency] private readonly RMCTargetZoneSystem _targetZone = default!;
    [Dependency] private readonly TemporarySpeedModifiersSystem _temporarySpeed = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    private static readonly EntProtoId<SkillDefinitionComponent> EnduranceSkill = "RMCSkillEndurance";
    private static readonly EntProtoId<SkillDefinitionComponent> MedicalSkill = "RMCSkillMedical";
    private static readonly EntProtoId BusyEffect = "RMCEffectHealBusy";
    private static readonly VerbCategory RemoveSplintCategory = new("rmc-splint-remove-verb", null);

    // the limbs a broken bone slows you down in
    private static readonly RMCTargetZone[] WalkingZones =
    [
        RMCTargetZone.LeftFoot,
        RMCTargetZone.RightFoot,
        RMCTargetZone.LeftLeg,
        RMCTargetZone.RightLeg,
        RMCTargetZone.Chest,
        RMCTargetZone.Abdomen,
        RMCTargetZone.Head,
    ];

    private readonly List<RMCTargetZone> _broken = new();
    private readonly List<RMCTargetZone> _splinted = new();
    private readonly List<RMCTargetZone> _walkedOn = new();

    private bool _bonesCanBreak;

    public override void Initialize()
    {
        SubscribeLocalEvent<RMCBonesComponent, RMCLimbDamagedEvent>(OnLimbDamaged);
        SubscribeLocalEvent<RMCBonesComponent, RMCLimbFlagsChangedEvent>(OnLimbFlagsChanged);
        SubscribeLocalEvent<RMCBonesComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshMovementSpeed);
        SubscribeLocalEvent<RMCBonesComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<RMCBrokenBonesComponent, MoveEvent>(OnBrokenBonesMove);

        InitializeSplints();

        Subs.CVar(_config, RMCCVars.RMCBonesCanBreak, v => _bonesCanBreak = v, true);
    }

    private void OnLimbDamaged(Entity<RMCBonesComponent> ent, ref RMCLimbDamagedEvent args)
    {
        var brute = args.IncomingBrute;
        if (brute <= FixedPoint2.Zero || !TryComp(ent, out RMCLimbHealthComponent? limbHealth))
            return;

        Entity<RMCLimbHealthComponent?> limbs = (ent.Owner, limbHealth);
        RollSplintBreak(ent, limbs, args.Zone, args.Brute);
        if (_bonesCanBreak && RollBreak(ent, limbs, args.Zone, brute, args.Brute))
            return;

        if (brute > ent.Comp.ScreamMinBrute &&
            _limbHealth.HasLimbFlags(limbs, args.Zone, RMCLimbFlags.Broken) &&
            _random.Prob(ent.Comp.ScreamChance))
        {
            Scream(ent);
        }
    }

    private void OnLimbFlagsChanged(Entity<RMCBonesComponent> ent, ref RMCLimbFlagsChangedEvent args)
    {
        const RMCLimbFlags boneFlags = RMCLimbFlags.Broken | RMCLimbFlags.Splinted;
        if (((args.OldFlags ^ args.NewFlags) & boneFlags) == RMCLimbFlags.None)
            return;

        _movementSpeed.RefreshMovementSpeedModifiers(ent);

        if (_net.IsClient)
            return;

        if (!HasUnsplintedBreak(ent))
        {
            RemComp<RMCBrokenBonesComponent>(ent);
            return;
        }

        if (EnsureComp<RMCBrokenBonesComponent>(ent, out var broken))
            return;

        broken.NextEffects = _timing.CurTime + ent.Comp.BrokenEffectsEvery;
    }

    // every broken bone in the legs / feet and body adds to one slowdown and a splint takes most of it away
    private void OnRefreshMovementSpeed(Entity<RMCBonesComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (!TryComp(ent, out RMCLimbHealthComponent? limbHealth))
            return;

        // TODO RMC14 missing limbs and eschar slow you down too
        // TODO RMC14 in a wheelchair the arms hands and body slow the chair down instead
        var slowdown = 0f;
        foreach (var zone in WalkingZones)
        {
            var flags = _limbHealth.GetLimb((ent.Owner, limbHealth), zone).Flags;
            if (flags.HasFlag(RMCLimbFlags.Splinted))
                slowdown += ent.Comp.SplintedSlowdown;
            else if (flags.HasFlag(RMCLimbFlags.Broken))
                slowdown += ent.Comp.BrokenSlowdown;
        }

        if (slowdown <= 0 || _temporarySpeed.CalculateSpeedModifier(ent, slowdown) is not { } multiplier)
            return;

        args.ModifySpeed(multiplier, multiplier);
    }

    // only you can tell your own bone is broken but everyone can see a splint and which limb its on
    private void OnExamined(Entity<RMCBonesComponent> ent, ref ExaminedEvent args)
    {
        var self = args.Examiner == ent.Owner;
        if (self)
            _limbHealth.GetLimbsWithFlags(ent.Owner, RMCLimbFlags.Broken, _broken);
        else
            _broken.Clear();

        _limbHealth.GetLimbsWithFlags(ent.Owner, RMCLimbFlags.Splinted, _splinted);
        if (_broken.Count == 0 && _splinted.Count == 0)
            return;

        var target = Identity.Entity(ent, EntityManager);
        using (args.PushGroup(nameof(RMCBonesSystem), -1))
        {
            // a broken bone with a splint on gets one line for both
            foreach (var zone in _broken)
            {
                var flags = _limbHealth.GetLimb(ent.Owner, zone).Flags;
                args.PushMarkup(Loc.GetString(flags.HasFlag(RMCLimbFlags.Splinted) ? "rmc-bones-examine-broken-splinted" : "rmc-bones-examine-broken",
                    ("limb", LimbName(zone)),
                    ("nano", flags.HasFlag(RMCLimbFlags.Nanosplinted))));
            }

            foreach (var zone in _splinted)
            {
                if (_broken.Contains(zone))
                    continue;

                var nano = _limbHealth.HasLimbFlags(ent.Owner, zone, RMCLimbFlags.Nanosplinted);
                args.PushMarkup(Loc.GetString(self ? "rmc-splint-examine-self" : "rmc-splint-examine",
                    ("target", target),
                    ("limb", LimbName(zone)),
                    ("nano", nano)));
            }
        }
    }

    private void OnBrokenBonesMove(Entity<RMCBrokenBonesComponent> ent, ref MoveEvent args)
    {
        // the event also fires when the mob only turns
        if (args.NewPosition.Equals(args.OldPosition))
            return;

        ent.Comp.LastMoved = _timing.CurTime;
    }

    // a limb needs enough brute on it from before the hit to break, and the more of the hit that gets past the internal armour the likelier it is
    private bool RollBreak(
        Entity<RMCBonesComponent> ent,
        Entity<RMCLimbHealthComponent?> limbs,
        RMCTargetZone zone,
        FixedPoint2 brute,
        FixedPoint2 landed)
    {
        if (!_limbHealth.TryGetDefinition(limbs, zone, out var definition))
            return false;

        // TODO RMC14 a hit that would break a bone thats already broken stops it knitting back together
        var limb = _limbHealth.GetLimb(limbs, zone);
        if (limb.Flags.HasFlag(RMCLimbFlags.Broken))
            return false;

        // the hit is already on the ledger so take it back off for the brute from before it
        var bruteBefore = limb.Brute - landed;
        if (bruteBefore <= definition.BreakThreshold)
            return false;

        var damage = _limbHealth.ReduceInternalDamage(limbs, zone, brute.Double() * ent.Comp.BreakDamageMultiplier, bruteBefore);
        var chance = Math.Min(1, damage * ent.Comp.BreakChancePerDamage);
        return _random.Prob((float) chance) && TryBreakBone(ent.AsNullable(), zone);
    }

    private void Scream(Entity<RMCBonesComponent> ent)
    {
        if (HasComp<RMCUnconsciousComponent>(ent))
            return;

        _emote.TryEmoteWithChat(ent, ent.Comp.ScreamEmote, cooldown: ent.Comp.ScreamCooldown);
    }

    /// <summary>
    ///     the mobs endurance decides it unless a chance is given and the bone break chance event can still change it,
    ///     gives false when the mob has no bones that break, the limb is missing or already broken or it withstood the blow,
    /// </summary>
    /// <param name="chance">from 0 to 1, null rolls against endurance</param>
    public bool TryBreakBone(Entity<RMCBonesComponent?> ent, RMCTargetZone zone, float? chance = null)
    {
        if (_net.IsClient || !Resolve(ent, ref ent.Comp, false))
            return false;

        zone = zone.ToDamageZone();
        if (!_limbHealth.TryGetDefinition(ent.Owner, zone, out _) ||
            _limbHealth.IsMissing(ent.Owner, zone) ||
            _limbHealth.HasLimbFlags(ent.Owner, zone, RMCLimbFlags.Broken))
        {
            return false;
        }

        // anyone at endurance 2 or less always breaks and every level past that cuts the chance more
        chance ??= 1f / Math.Clamp(_skills.GetSkill(ent.Owner, EnduranceSkill) - 1, 1, 100);
        var ev = new RMCBoneBreakChanceEvent(zone, chance.Value);
        RaiseLocalEvent(ent, ref ev);

        var limb = LimbName(zone);
        var target = Identity.Entity(ent, EntityManager);
        if (!_random.Prob(Math.Clamp(ev.Chance, 0f, 1f)))
        {
            _popup.PopupEntity(Loc.GetString("rmc-bones-withstand-self", ("limb", limb)), ent, ent, PopupType.MediumCaution);
            _popup.PopupEntity(Loc.GetString("rmc-bones-withstand-others", ("target", target)), ent, Filter.PvsExcept(ent), true, PopupType.SmallCaution);
            return false;
        }

        if (!_limbHealth.AddLimbFlags(ent.Owner, zone, RMCLimbFlags.Broken))
            return false;

        // TODO RMC14 pain from the break and the limb counting as hurt until its fixed
        _popup.PopupEntity(Loc.GetString("rmc-bones-break-self", ("limb", limb)), ent, ent, PopupType.LargeCaution);
        _popup.PopupEntity(Loc.GetString("rmc-bones-break-others", ("target", target)), ent, Filter.PvsExcept(ent), true, PopupType.MediumCaution);
        _audio.PlayPvs(ent.Comp.BreakSound, ent);
        Scream((ent.Owner, ent.Comp));
        return true;
    }

    private bool HasUnsplintedBreak(EntityUid mob)
    {
        _limbHealth.GetLimbsWithFlags(mob, RMCLimbFlags.Broken, _broken);
        foreach (var zone in _broken)
        {
            if (!_limbHealth.HasLimbFlags(mob, zone, RMCLimbFlags.Splinted))
                return true;
        }

        return false;
    }

    private bool IsUnsplintedBreak(Entity<RMCLimbHealthComponent?> limbs, RMCTargetZone zone)
    {
        var flags = _limbHealth.GetLimb(limbs, zone).Flags;
        return flags.HasFlag(RMCLimbFlags.Broken) && !flags.HasFlag(RMCLimbFlags.Splinted);
    }

    // the arm and the hand on that side each get their own roll to make the hand let go
    private void DropFromBrokenHands(Entity<RMCBonesComponent> ent, Entity<RMCLimbHealthComponent?> limbs)
    {
        foreach (var handId in _hands.EnumerateHands(ent.Owner))
        {
            if (!_hands.TryGetHand(ent.Owner, handId, out var hand) ||
                GetHandZones(hand.Value.Location) is not { } zones ||
                !_hands.TryGetHeldItem(ent.Owner, handId, out _))
            {
                continue;
            }

            if (!RollDrop(ent, limbs, zones.Arm) && !RollDrop(ent, limbs, zones.Hand))
                continue;

            if (!_hands.TryDrop(ent.Owner, handId, checkActionBlocker: false))
                continue;

            var handName = LimbName(zones.Hand);
            var cry = _random.Next(3);
            var target = Identity.Entity(ent, EntityManager);
            _popup.PopupEntity(Loc.GetString("rmc-bones-drop-self", ("cry", cry), ("hand", handName)), ent, ent, PopupType.MediumCaution);
            _popup.PopupEntity(Loc.GetString("rmc-bones-drop-others", ("cry", cry), ("target", target), ("hand", handName)), ent, Filter.PvsExcept(ent), true, PopupType.SmallCaution);
        }
    }

    private bool RollDrop(Entity<RMCBonesComponent> ent, Entity<RMCLimbHealthComponent?> limbs, RMCTargetZone zone)
    {
        return IsUnsplintedBreak(limbs, zone) && _random.Prob(ent.Comp.DropChance);
    }

    private static (RMCTargetZone Arm, RMCTargetZone Hand)? GetHandZones(HandLocation location)
    {
        return location switch
        {
            HandLocation.Left => (RMCTargetZone.LeftArm, RMCTargetZone.LeftHand),
            HandLocation.Right => (RMCTargetZone.RightArm, RMCTargetZone.RightHand),
            _ => null,
        };
    }

    // standing on two legs that both have a break without a splint or a missing part can knock the mob over
    private void TryFallOnBrokenLegs(Entity<RMCBonesComponent> ent, Entity<RMCLimbHealthComponent?> limbs)
    {
        if (_standing.IsDown(ent) ||
            _buckle.IsBuckled(ent) ||
            !_random.Prob(ent.Comp.FallChance) ||
            !IsLegCrippled(limbs, RMCTargetZone.LeftLeg, RMCTargetZone.LeftFoot) ||
            !IsLegCrippled(limbs, RMCTargetZone.RightLeg, RMCTargetZone.RightFoot) ||
            !_stun.TryParalyze(ent, ent.Comp.FallKnockdown, false))
        {
            return;
        }

        // TODO RMC14 cry out in pain and strong painkillers hide this
        _popup.PopupEntity(Loc.GetString("rmc-bones-fall"), ent, ent, PopupType.MediumCaution);
    }

    private bool IsLegCrippled(Entity<RMCLimbHealthComponent?> limbs, RMCTargetZone leg, RMCTargetZone foot)
    {
        return IsUnsplintedBreak(limbs, leg) ||
               IsUnsplintedBreak(limbs, foot) ||
               _limbHealth.IsMissing(limbs, leg) ||
               _limbHealth.IsMissing(limbs, foot);
    }

    private void HurtOrgansByWalking(Entity<RMCBonesComponent> ent, Entity<RMCLimbHealthComponent?> limbs, RMCBrokenBonesComponent broken)
    {
        if (_timing.CurTime - broken.LastMoved >= ent.Comp.WalkingWindow || _standing.IsDown(ent))
            return;

        _limbHealth.GetLimbsWithFlags(limbs, RMCLimbFlags.Broken, _walkedOn);
        foreach (var zone in _walkedOn)
        {
            if (!IsUnsplintedBreak(limbs, zone) ||
                !_limbHealth.HasOrgans(limbs, zone) ||
                !_random.Prob(ent.Comp.WalkingOrganDamageChance))
            {
                continue;
            }

            var damage = _random.Next(ent.Comp.WalkingOrganDamageMin, ent.Comp.WalkingOrganDamageMax + 1);
            if (!_organs.TryDamageRandomOrgan(ent.Owner, zone, damage))
                continue;

            // TODO RMC14 pain from it and strong painkillers hide this
            _popup.PopupEntity(Loc.GetString("rmc-bones-walking-organ", ("limb", LimbName(zone))), ent, ent, PopupType.MediumCaution);
        }
    }

    private string LimbName(RMCTargetZone zone)
    {
        return Loc.GetString($"rmc-target-zone-{zone}");
    }

    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<RMCBrokenBonesComponent, RMCBonesComponent, RMCLimbHealthComponent>();
        while (query.MoveNext(out var uid, out var broken, out var bones, out var limbHealth))
        {
            if (time < broken.NextEffects)
                continue;

            broken.NextEffects = time + bones.BrokenEffectsEvery;

            // the dead and anyone in stasis are left alone
            if (_mobState.IsDead(uid) || HasComp<CMInStasisComponent>(uid))
                continue;

            DropFromBrokenHands((uid, bones), (uid, limbHealth));
            TryFallOnBrokenLegs((uid, bones), (uid, limbHealth));
            HurtOrgansByWalking((uid, bones), (uid, limbHealth), broken);

            // TODO RMC14 walking about on a break without a splint also has a 2 percent chance of internal bleeding or plain bleeding on a hand or foot
        }
    }
}
