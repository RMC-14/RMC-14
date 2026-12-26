using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.InteropServices;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Damage;
using Content.Shared._RMC14.DoAfter;
using Content.Shared._RMC14.Medical.Stasis;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared.Body.Part;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Popups;
using Content.Shared.Rejuvenate;
using Content.Shared.Stacks;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.Medical.Wounds;

public abstract partial class SharedWoundsSystem : EntitySystem
{
    private static readonly EntProtoId<SkillDefinitionComponent> EnduranceSkill = "RMCSkillEndurance";

    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedRMCDamageableSystem _rmcDamageable = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private RMCDoAfterSystem _rmcDoAfter = default!;
    [Dependency] private SkillsSystem _skills = default!;
    [Dependency] private SharedStackSystem _stacks = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    private float _bloodlossMultiplier = 1;
    private float _bleedTimeMultiplier = 1;

    public override void Initialize()
    {
        SubscribeLocalEvent<MobStateComponent, CMBleedAttemptEvent>(OnMobStateBleedAttempt);

        SubscribeLocalEvent<WoundableComponent, DamageChangedEvent>(OnWoundableDamaged);
        SubscribeLocalEvent<WoundableComponent, CMBleedEvent>(OnWoundableBleed);

        // TODO RMC14 anti-bleed medicines
        SubscribeLocalEvent<WoundedComponent, RejuvenateEvent>(OnWoundedRejuvenate);
        SubscribeLocalEvent<WoundedComponent, EntityUnpausedEvent>(OnWoundedUnpaused);

        SubscribeLocalEvent<WoundTreaterComponent, UseInHandEvent>(OnWoundTreaterUseInHand);
        SubscribeLocalEvent<WoundTreaterComponent, AfterInteractEvent>(OnWoundTreaterAfterInteract);
        SubscribeLocalEvent<WoundTreaterComponent, TreatWoundDoAfterEvent>(OnWoundTreaterDoAfter);

        SubscribeLocalEvent<EscharComponent, ComponentStartup>(OnEscharAdded);
        SubscribeLocalEvent<EscharComponent, ComponentShutdown>(OnEscharRemoved);

        Subs.CVar(_config, RMCCVars.CMBloodlossMultiplier, v => _bloodlossMultiplier = v, true);
        Subs.CVar(_config, RMCCVars.CMBleedTimeMultiplier, v => _bleedTimeMultiplier = v, true);
    }

    private void OnMobStateBleedAttempt(Entity<MobStateComponent> ent, ref CMBleedAttemptEvent args)
    {
        if (ent.Comp.CurrentState == MobState.Dead)
            args.Cancelled = true;
    }

    private void OnWoundableDamaged(Entity<WoundableComponent> ent, ref DamageChangedEvent args)
    {
        if (_timing.ApplyingState)
            return;

        if (args.DamageDelta == null)
            return;

        FixedPoint2? limit = HasComp<WoundTreaterComponent>(args.Tool)
            ? FixedPoint2.New(0.5f)
            : null;

        TryHealWounds((ent.Owner, args.Damageable), args.DamageDelta, limit);

        if (args.DamageIncreased)
        {
            foreach (var woundGroup in ent.Comp.WoundGroups)
            {
                TryAddWound(ent, woundGroup.Key, args.DamageDelta, woundGroup.Value);

                if (woundGroup.Value != WoundType.Brute ||
                    !_net.IsServer ||
                    args.Origin is null ||
                    HasComp<WoundableUntreatableComponent>(ent) ||
                    !_prototypes.TryIndex(woundGroup.Key, out var bruteGroup) ||
                    !args.DamageDelta.TryGetDamageInGroup(bruteGroup, out var bruteDamage) ||
                    bruteDamage <= FixedPoint2.New(10) ||
                    !_random.Prob(GetInternalBleedingChance(ent, bruteDamage)))
                    continue;

                TryAddInternalBleeding(ent);
            }

            // TODO: Add fracture-movement injuries here once fracture mechanics are implemented.

            if (_net.IsServer)
                TryAddEscharFromBodyDamage(ent.Owner, args.Damageable);
        }
    }

    private float GetInternalBleedingChance(EntityUid body, FixedPoint2 bruteDamage)
    {
        var endurance = _skills.GetSkill(body, EnduranceSkill);
        var baseChance = Math.Clamp(bruteDamage.Float() * (2f / 3f) / 100f, 0f, 1f);
        return baseChance * MathF.Pow(0.91f, endurance);
    }

    public bool TryAddInternalBleeding(
        EntityUid body,
        BodyPartType? bodyPart = null,
        BodyPartSymmetry? symmetry = null)
    {
        if (!_config.GetCVar(RMCCVars.RMCInternalBleedSystem))
            return false;

        if (!HasComp<BloodstreamComponent>(body))
            return false;

        var candidates = _body.GetBodyChildren(body)
            .Where(part => part.Component.PartType is not (BodyPartType.Other or BodyPartType.Tail or BodyPartType.Hand or BodyPartType.Foot))
            .Where(part => bodyPart == null || part.Component.PartType == bodyPart)
            .Where(part => symmetry == null || part.Component.Symmetry == symmetry)
            .ToArray();

        if (candidates.Length == 0)
            return false;

        var selected = candidates[_random.Next(candidates.Length)].Component;
        var wounded = EnsureComp<WoundedComponent>(body);
        var index = wounded.InternalBleeds.FindIndex(entry =>
            entry.BodyPart == selected.PartType && entry.Symmetry == selected.Symmetry);

        if (index >= 0)
        {
            var existing = wounded.InternalBleeds[index];
            wounded.InternalBleeds[index] = existing with { Severity = Math.Min(existing.Severity + 1, 3) };
        }
        else
        {
            wounded.InternalBleeds.Add(new InternalBleedingEntry(selected.PartType, selected.Symmetry, 1));
        }

        Dirty(body, wounded);
        return true;
    }

    public bool TryRepairInternalBleeding(EntityUid body, BodyPartType bodyPart, BodyPartSymmetry symmetry)
    {
        if (!TryComp(body, out WoundedComponent? wounded))
            return false;

        var index = wounded.InternalBleeds.FindIndex(entry =>
            entry.BodyPart == bodyPart && entry.Symmetry == symmetry);

        if (index < 0)
            return false;

        wounded.InternalBleeds.RemoveAt(index);
        Dirty(body, wounded);

        if (wounded.Wounds.Count == 0 && wounded.InternalBleeds.Count == 0)
            RemCompDeferred<WoundedComponent>(body);

        return true;
    }

    protected float GetInternalBleedingRate(InternalBleedingEntry entry)
    {
        return entry.Severity * 0.5f * _bloodlossMultiplier;
    }

    private void OnWoundableBleed(Entity<WoundableComponent> ent, ref CMBleedEvent args)
    {
        args.Handled = true;
    }

    private void OnWoundedRejuvenate(Entity<WoundedComponent> ent, ref RejuvenateEvent args)
    {
        RemCompDeferred<WoundedComponent>(ent);
    }

    private void OnWoundedUnpaused(Entity<WoundedComponent> ent, ref EntityUnpausedEvent args)
    {
        var wounds = CollectionsMarshal.AsSpan(ent.Comp.Wounds);
        foreach (ref var wound in wounds)
        {
            if (wound.StopBleedAt != null)
                wound.StopBleedAt = wound.StopBleedAt + args.PausedTime;
        }

        ent.Comp.UpdateAt += args.PausedTime;
        Dirty(ent);
    }

    private void OnWoundTreaterUseInHand(Entity<WoundTreaterComponent> ent, ref UseInHandEvent args)
    {
        StartTreatment(args.User, args.User, ent, out var handled);
        args.Handled = handled;
    }

    private void OnWoundTreaterAfterInteract(Entity<WoundTreaterComponent> ent, ref AfterInteractEvent args)
    {
        if (!args.CanReach || args.Target == null)
            return;

        StartTreatment(args.User, args.Target.Value, ent, out var handled);
        args.Handled = handled;
    }

    private void OnWoundTreaterDoAfter(Entity<WoundTreaterComponent> treater, ref TreatWoundDoAfterEvent args)
    {
        var user = args.User;
        if (args.Handled ||
            args.Cancelled ||
            args.Target is not { } target ||
            !TryComp(target, out DamageableComponent? damageable))
        {
            return;
        }

        if (!CanTreatPopup(user, target, treater, out var wounded, out var damage, out var handled))
        {
            args.Handled = handled;
            return;
        }

        args.Handled = true;
        if (damage != FixedPoint2.Zero)
        {
            var total = _rmcDamageable.DistributeDamageCached((target, damageable), treater.Comp.Group, damage);
            if (treater.Comp.Group == "Burn")
                ClampEscharBurnHealing(target, damageable, total);
            _damageable.TryChangeDamage(target, total, true, damageable: damageable, origin: user, tool: args.Used);
        }

        var anyWounds = false;
        var wounds = CollectionsMarshal.AsSpan(wounded.Wounds);
        foreach (ref var wound in wounds)
        {
            if (wound.Type != treater.Comp.Wound || wound.Treated)
                continue;

            if (!treater.Comp.Treats && FixedPoint2.Abs(wound.Healed) < wound.Damage / 2)
                continue;

            wound.Treated = true;
            anyWounds = true;
        }

        if (anyWounds)
        {
            Dirty(target, wounded);
        }
        else if (damage == FixedPoint2.Zero)
        {
            if (user == target)
            {
                if (treater.Comp.NoWoundsOnUserPopup is { } popup)
                    _popup.PopupClient(Loc.GetString(popup), user, user);
            }
            else if (treater.Comp.NoWoundsOnTargetPopup is { } popup)
            {
                _popup.PopupClient(Loc.GetString(popup), user, user);
            }

            return;
        }

        _audio.PlayPredicted(treater.Comp.TreatEndSound, user, user);

        if (treater.Comp.Consumable)
        {
            if (TryComp(treater, out StackComponent? stack))
                _stacks.Use(treater, 2, stack);
            else if (_net.IsServer)
                QueueDel(treater);
        }
        else if (CanTreatPopup(user, target, treater, out _, out _, out _, false))
        {
            args.Repeat = true;
        }

        var userPopup = treater.Comp.UserPopup;
        var targetPopup = treater.Comp.TargetPopup;
        var othersPopup = treater.Comp.OthersPopup;
        if (!args.Repeat)
        {
            if (treater.Comp.UserFinishPopup != null)
                userPopup = treater.Comp.UserFinishPopup;

            if (treater.Comp.TargetFinishPopup != null)
                targetPopup = treater.Comp.TargetFinishPopup;

            if (treater.Comp.OthersFinishPopup != null)
                othersPopup = treater.Comp.OthersFinishPopup;
        }

        if (userPopup != null)
            _popup.PopupClient(Loc.GetString(userPopup, ("target", target)), target, user);

        if (user != target && targetPopup != null)
            _popup.PopupEntity(Loc.GetString(targetPopup, ("user", user)), target, target, PopupType.Large);

        if (user != target && othersPopup != null)
        {
            var others = Filter.PvsExcept(target).RemoveWhereAttachedEntity(e => e == user || e == target);
            _popup.PopupEntity(Loc.GetString(othersPopup, ("user", user), ("target", target)), user, others, true);
        }
    }

    private bool CanTreatPopup(EntityUid user,
        EntityUid target,
        Entity<WoundTreaterComponent> treater,
        [NotNullWhen(true)] out WoundedComponent? wounded,
        out FixedPoint2 damage,
        out bool handle,
        bool doPopups = true)
    {
        handle = false;
        wounded = default;
        damage = FixedPoint2.Zero;
        if (!HasComp<WoundableComponent>(target) &&
            !TryComp(target, out wounded))
        {
            return false;
        }

        if (HasComp<WoundableUntreatableComponent>(target))
            return false;

        var targetName = Identity.Name(target, EntityManager, user);
        var hasSkills = _skills.HasAllSkills(user, treater.Comp.Skills);
        if (!treater.Comp.CanUseUnskilled && !hasSkills)
        {
            if (doPopups)
                _popup.PopupClient(Loc.GetString("cm-wounds-failed-unskilled", ("treater", treater.Owner)), target, user, PopupType.SmallCaution);

            return false;
        }

        if (!TryComp(target, out wounded) ||
            wounded.Wounds.Count == 0)
        {
            if (wounded is { InternalBleeds.Count: > 0 })
            {
                if (doPopups)
                    _popup.PopupClient(Loc.GetString("cm-wounds-internal-bleeding"), target, user, PopupType.SmallCaution);

                return false;
            }

            if (user == target)
            {
                if (doPopups && treater.Comp.NoneSelfPopup is { } selfPopup)
                    _popup.PopupClient(Loc.GetString(selfPopup), target, user);

                return false;
            }

            if (doPopups && treater.Comp.NoneOtherPopup is { } otherPopup)
                _popup.PopupClient(Loc.GetString(otherPopup, ("target", target)), target, user);

            return false;
        }

        var treaterDamage = hasSkills ? treater.Comp.Damage : treater.Comp.UnskilledDamage;
        var max = treaterDamage ?? FixedPoint2.Zero;
        var untreated = false;
        var surgeryUntreated = false;
        var otherUntreated = false;
        var divisor = FixedPoint2.New(2);
        var wounds = CollectionsMarshal.AsSpan(wounded.Wounds);
        foreach (ref var wound in wounds)
        {
            if (wound.Type == WoundType.Surgery &&
                treater.Comp.Wound != WoundType.Surgery &&
                !wound.Treated)
            {
                surgeryUntreated = true;
            }

            if (wound.Type != treater.Comp.Wound && !wound.Treated)
                otherUntreated = true;

            if (wound.Type != treater.Comp.Wound)
                continue;

            if (treater.Comp.Treats && wound.Treated)
                continue;

            if (max == FixedPoint2.Zero)
            {
                if (!wound.Treated)
                    untreated = true;

                continue;
            }

            var limit = wound.Damage / divisor;
            if (FixedPoint2.Abs(wound.Healed) < limit)
                damage += -FixedPoint2.Min(limit - wound.Healed, FixedPoint2.Abs(max - damage));

            if (damage <= max)
                break;

            if (!wound.Treated)
                untreated = true;
        }

        if (untreated || damage != FixedPoint2.Zero)
        {
            if (treater.Comp.Consumable &&
                TryComp(treater, out StackComponent? stack) &&
                _stacks.GetCount(treater, stack) < 2)
            {
                _popup.PopupClient(Loc.GetString("cm-wounds-failed-not-enough", ("treater", treater.Owner)), target, user, PopupType.SmallCaution);
                return false;
            }

            return true;
        }

        if (doPopups)
        {
            if (surgeryUntreated)
                _popup.PopupClient(Loc.GetString("cm-wounds-open-cut", ("target", targetName), ("treater", treater.Owner)), target, user, PopupType.SmallCaution);
            else if (otherUntreated)
                _popup.PopupClient(Loc.GetString("cm-wounds-cannot-treat", ("treater", treater.Owner)), target, user, PopupType.SmallCaution);
            else if (wounded.InternalBleeds.Count > 0)
                _popup.PopupClient(Loc.GetString("cm-wounds-internal-bleeding"), target, user, PopupType.SmallCaution);
            else
                _popup.PopupClient(Loc.GetString("cm-wounds-already-treated", ("target", target)), target, user);
        }

        wounded = default;
        return false;
    }

    private void StartTreatment(EntityUid user, EntityUid target, Entity<WoundTreaterComponent> treater, out bool handled)
    {
        handled = false;
        if (!CanTreatPopup(user, target, treater, out _, out var damage, out handled))
            return;

        handled = true;
        var delay = _skills.GetDelay(user, treater);
        if (delay > TimeSpan.Zero)
            _popup.PopupClient(Loc.GetString("cm-wounds-start-fumbling", ("name", treater.Owner)), target, user);

        var scaling = treater.Comp.ScalingDoAfter;
        scaling *= _skills.GetSkillDelayMultiplier(user, treater.Comp.DoAfterSkill, treater.Comp.DoAfterSkillMultipliers);
        if (user == target)
            scaling *= treater.Comp.SelfTargetDoAfterMultiplier;

        if (scaling > TimeSpan.Zero)
        {
            var scaledDoAfter = scaling * Math.Abs(damage.Double());
            if (scaledDoAfter > TimeSpan.Zero)
            {
                delay += scaledDoAfter;
            }
        }

        if (user != target && treater.Comp.TargetStartPopup != null)
            _popup.PopupEntity(Loc.GetString(treater.Comp.TargetStartPopup, ("user", user)), target, target, PopupType.Medium);

        var ev = new TreatWoundDoAfterEvent();
        var doAfter = new DoAfterArgs(EntityManager, user, delay, ev, treater, target, treater)
        {
            BreakOnMove = true,
            BreakOnHandChange = true,
            NeedHand = true,
            CancelDuplicate = true,
            DuplicateCondition = DuplicateConditions.SameEvent,
            TargetEffect = "RMCEffectHealBusy",
            MovementThreshold = 0.5f,
        };

        _rmcDoAfter.TryCancel(user, treater.Comp.CurrentDoAfter);
        if (!_doAfter.TryStartDoAfter(doAfter, out var doAfterId))
            return;

        treater.Comp.CurrentDoAfter = doAfterId.Value.Index;
        DirtyField(treater, treater.Comp, nameof(WoundTreaterComponent.CurrentDoAfter));

        _audio.PlayPredicted(treater.Comp.TreatBeginSound, user, user);
    }

    private void TryAddWound(Entity<WoundableComponent> woundable,
        ProtoId<DamageGroupPrototype> groupId,
        DamageSpecifier damage,
        WoundType type)
    {
        if (!_prototypes.TryIndex(groupId, out var group) ||
            !damage.TryGetDamageInGroup(group, out var total) ||
            total <= FixedPoint2.Zero)
        {
            return;
        }

        AddWound((woundable, woundable), total, type);
    }

    public void TryHealWounds(Entity<DamageableComponent, WoundedComponent?> wounded, DamageSpecifier damage, FixedPoint2? limit = null)
    {
        var (uid, damageable, comp) = wounded;
        if (!Resolve(wounded, ref comp, false))
            return;

        if (comp.Wounds.Count == 0)
            return;

        foreach (var woundGroup in comp.WoundGroups)
        {
            HealOrRemove((uid, damageable, comp), woundGroup.Key, woundGroup.Value, damage, limit);
        }
    }

    private void HealOrRemove(Entity<DamageableComponent, WoundedComponent> wounded,
        ProtoId<DamageGroupPrototype> group,
        WoundType type,
        DamageSpecifier damage,
        FixedPoint2? limit = null)
    {
        if (wounded.Comp1.DamagePerGroup.GetValueOrDefault(group) <= FixedPoint2.Zero)
        {
            RemoveWounds((wounded, wounded), type);
        }
        else if (_prototypes.TryIndex(group, out var bruteGroup) &&
                 damage.TryGetDamageInGroup(bruteGroup, out var bruteDelta))
        {
            TryHealWounds((wounded, wounded), type, bruteDelta, limit);
        }
    }

    public void TryHealWounds(Entity<WoundedComponent?> wounded,
        WoundType type,
        FixedPoint2 amount,
        FixedPoint2? limit = null)
    {
        if (amount >= FixedPoint2.Zero)
            return;

        if (!Resolve(wounded, ref wounded.Comp, false) ||
            wounded.Comp.Wounds.Count == 0)
        {
            return;
        }

        limit ??= FixedPoint2.New(1f);
        var wounds = CollectionsMarshal.AsSpan(wounded.Comp.Wounds);
        for (var i = 0; i < wounds.Length; i++)
        {
            ref var wound = ref wounds[i];
            if (wound.Type != type)
                continue;

            var healing = -FixedPoint2.Max(-(wound.Damage * limit.Value - wound.Healed), amount);
            if (healing == FixedPoint2.Zero)
                continue;

            wound.Healed += healing;
            amount += healing;

            if (amount == FixedPoint2.Zero)
                break;
        }
    }

    public void AddWound(Entity<WoundableComponent?> woundable, FixedPoint2 total, WoundType type, TimeSpan? fixedDuration = null)
    {
        if (!Resolve(woundable, ref woundable.Comp, false))
            return;

        var bloodloss = 0f;
        if (type != WoundType.Burn &&
            total >= woundable.Comp.BleedMinDamage)
        {
            bloodloss = total.Float() * woundable.Comp.BloodLossMultiplier;
        }

        bloodloss *= _bloodlossMultiplier;

        var time = _timing.CurTime;
        var duration = fixedDuration ?? total.Float() * woundable.Comp.DurationMultiplier * _bleedTimeMultiplier;
        if (EnsureComp<WoundedComponent>(woundable, out var wounded))
        {
            var wounds = CollectionsMarshal.AsSpan(wounded.Wounds);
            for (var i = wounds.Length - 1; i >= 0; i--)
            {
                ref var wound = ref wounds[i];
                if (wound.Type != type)
                    continue;

                if (wound.StopBleedAt is not { } stopBleedAt || time >= stopBleedAt)
                    continue;

                if (wound.Bloodloss > 0)
                {
                    wound.Bloodloss += bloodloss / 1.5f;
                    wound.StopBleedAt = stopBleedAt + duration / 1.5f;
                    bloodloss = 0;
                    duration = TimeSpan.Zero;
                    break;
                }
            }
        }

        wounded.WoundGroups = woundable.Comp.WoundGroups;

        TimeSpan? newDuration = duration == TimeSpan.MaxValue ? null : time + duration;
        var newWound = new Wound(total, FixedPoint2.Zero, bloodloss, newDuration, type, false);
        wounded.Wounds.Add(newWound);
        Dirty(woundable, wounded);

        var ev = new RMCWoundAddedEvent(newWound);
        RaiseLocalEvent(woundable, ref ev);
    }

    public void RemoveWounds(Entity<WoundedComponent?> wounded, WoundType type)
    {
        if (!Resolve(wounded, ref wounded.Comp, false))
            return;

        var wounds = wounded.Comp.Wounds;
        for (var i = wounds.Count - 1; i >= 0; i--)
        {
            if (wounds[i].Type == type)
                wounds.RemoveSwap(i);
        }
    }

    public bool TryAddEschar(EntityUid body, EntityUid? targetPart = null)
    {
        return TryAddEschar(body, targetPart, 30f);
    }

    /// <summary>
    /// Adds eschar to a targeted limb when one is supplied, or randomly selects an eligible organic limb.
    /// The optional damage argument is a future-facing hook for limb-targeted burn damage.
    /// </summary>
    public bool TryAddEschar(EntityUid body, EntityUid? targetPart, float burnDamage)
    {
        if (!_config.GetCVar(RMCCVars.RMCEscharSystem))
            return false;

        if (burnDamage < 30f)
            return false;

        if (!_random.Prob(0.5f))
            return false;

        EntityUid selected;
        if (targetPart is { } targeted && CanAddEschar(targeted))
        {
            selected = targeted;
        }
        else
        {
            var candidates = _body.GetBodyChildren(body)
                .Where(child => CanAddEschar(child.Id))
                .Select(child => child.Id)
                .ToArray();

            if (candidates.Length == 0)
                return false;

            selected = candidates[_random.Next(candidates.Length)];
        }

        EnsureComp<EscharComponent>(selected);
        return true;
    }

    private bool TryAddEscharFromBodyDamage(EntityUid body, DamageableComponent damageable)
    {
        if (damageable.DamagePerGroup.GetValueOrDefault("Burn") < FixedPoint2.New(30))
            return false;

        return TryAddEschar(body, null, damageable.DamagePerGroup.GetValueOrDefault("Burn").Float());
    }

    private bool CanAddEschar(EntityUid part)
    {
        if (HasComp<EscharComponent>(part) ||
            HasComp<WoundableUntreatableComponent>(part))
        {
            return false;
        }

        if (!TryComp<BodyPartComponent>(part, out var bodyPart))
            return false;

        return bodyPart.PartType != BodyPartType.Tail &&
               bodyPart.PartType != BodyPartType.Other;
    }

    public bool RemoveEschar(EntityUid body)
    {
        if (!_config.GetCVar(RMCCVars.RMCEscharSystem))
        {
            var existingRemoved = false;
            foreach (var (part, _) in _body.GetBodyChildren(body))
            {
                if (RemComp<EscharComponent>(part))
                    existingRemoved = true;
            }
            return existingRemoved;
        }

        var removed = false;
        foreach (var (part, _) in _body.GetBodyChildren(body))
        {
            if (RemComp<EscharComponent>(part))
                removed = true;
        }

        return removed;
    }

    public bool RemoveEschar(EntityUid body, EntityUid part)
    {
        if (TryComp<BodyPartComponent>(part, out var bodyPart) && bodyPart.Body == body)
            return RemComp<EscharComponent>(part);

        return false;
    }

    public bool HasEschar(EntityUid body)
    {
        return _body.GetBodyChildren(body).Any(child => HasComp<EscharComponent>(child.Id));
    }

    public bool HasEschar(EntityUid body, EntityUid part)
    {
        return TryComp<BodyPartComponent>(part, out var bodyPart) &&
               bodyPart.Body == body &&
               HasComp<EscharComponent>(part);
    }

    public void ClampEscharBurnHealing(EntityUid body, DamageableComponent damageable, DamageSpecifier healing)
    {
        if (!_config.GetCVar(RMCCVars.RMCEscharSystem))
            return;

        var threshold = GetEscharHealingThreshold(body);
        if (threshold <= FixedPoint2.Zero)
            return;

        var burnDamage = damageable.DamagePerGroup.GetValueOrDefault("Burn");
        var allowedHealing = burnDamage - threshold;
        if (allowedHealing <= FixedPoint2.Zero)
        {
            healing.DamageDict.Clear();
            return;
        }

        var _ = FixedPoint2.Zero;
        var totalBurnHealing = FixedPoint2.Zero;
        foreach (var damage in healing.DamageDict.Values)
        {
            if (damage < FixedPoint2.Zero)
                totalBurnHealing -= damage;
        }

        if (totalBurnHealing <= allowedHealing)
            return;

        var scale = allowedHealing / totalBurnHealing;
        var keys = healing.DamageDict.Keys.ToArray();
        foreach (var key in keys)
        {
            if (healing.DamageDict[key] < FixedPoint2.Zero)
                healing.DamageDict[key] *= scale;
        }
    }

    public FixedPoint2 GetEscharHealingThreshold(EntityUid body)
    {
        if (!_config.GetCVar(RMCCVars.RMCEscharSystem))
            return FixedPoint2.Zero;

        var escharCount = _body.GetBodyChildren(body).Count(child => HasComp<EscharComponent>(child.Id));
        return FixedPoint2.New(escharCount * 5);
    }

    private void OnEscharAdded(Entity<EscharComponent> ent, ref ComponentStartup args)
    {
        // TODO: Future pain work: eschar should apply 10 pain while present.

        if (!TryComp<BodyPartComponent>(ent, out var bodyPart) ||
            bodyPart.Body is not { } body)
        {
            return;
        }

        if (bodyPart.PartType is BodyPartType.Leg or BodyPartType.Foot &&
            TryComp<MovementBodyPartComponent>(ent, out var movement))
        {
            EnsureComp<EscharMoveEffectComponent>(ent, out var effect);
            effect.WalkSpeed = movement.WalkSpeed;
            effect.SprintSpeed = movement.SprintSpeed;
            movement.WalkSpeed *= 0.75f;
            movement.SprintSpeed *= 0.75f;
            Dirty(ent, movement);
            Dirty(ent, effect);
            _body.UpdateMovementSpeed(body);
        }
    }

    private void OnEscharRemoved(Entity<EscharComponent> ent, ref ComponentShutdown args)
    {
        // TODO: Future pain work: eschar pain should be removed when eschar is removed.

        if (!TryComp<EscharMoveEffectComponent>(ent, out var effect) ||
            !TryComp<MovementBodyPartComponent>(ent, out var movement))
        {
            return;
        }

        movement.WalkSpeed = effect.WalkSpeed;
        movement.SprintSpeed = effect.SprintSpeed;
        RemComp<EscharMoveEffectComponent>(ent);
        Dirty(ent, movement);

        if (TryComp<BodyPartComponent>(ent, out var bodyPart) && bodyPart.Body is { } body)
            _body.UpdateMovementSpeed(body);
    }

    public bool HasUntreated(Entity<WoundedComponent?> wounded, ProtoId<DamageGroupPrototype> group)
    {
        if (!Resolve(wounded, ref wounded.Comp, false) ||
            wounded.Comp.Wounds.Count == 0)
        {
            return false;
        }

        if (!wounded.Comp.WoundGroups.ContainsKey(group))
            return false;

        WoundType type = wounded.Comp.WoundGroups[group];

        var wounds = CollectionsMarshal.AsSpan(wounded.Comp.Wounds);
        foreach (ref var wound in wounds)
        {
            if (wound.Type == type && !wound.Treated)
                return true;
        }

        return false;
    }

    public bool HasUntreated(List<Wound> woundsList, Dictionary<ProtoId<DamageGroupPrototype>, WoundType> woundTypes, ProtoId<DamageGroupPrototype> group)
    {
        if (woundsList.Count == 0)
            return false;

        if (!woundTypes.ContainsKey(group))
            return false;

        var type = woundTypes[group];

        var wounds = CollectionsMarshal.AsSpan(woundsList);

        foreach (ref var wound in wounds)
        {
            if (wound.Type == type && !wound.Treated)
                return true;
        }

        return false;

    }
}

[ByRefEvent]
public record struct RMCWoundAddedEvent(Wound Wound);
