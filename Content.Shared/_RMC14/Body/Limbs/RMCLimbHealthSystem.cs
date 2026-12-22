using Content.Shared._RMC14.Armor;
using Content.Shared._RMC14.Body.Organs;
using Content.Shared._RMC14.Body.Zones;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Damage;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Random;
using Content.Shared._RMC14.Weapons.Ranged.IFF;
using Content.Shared.Body.Components;
using Content.Shared.Body.Events;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Projectiles;
using Content.Shared.Rejuvenate;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Body.Limbs;

public sealed class RMCLimbHealthSystem : EntitySystem
{
    [Dependency] private readonly SharedBodySystem _body = default!;
    [Dependency] private readonly IConfigurationManager _config = default!;
    [Dependency] private readonly GunIFFSystem _gunIFF = default!;
    [Dependency] private readonly INetManager _net = default!;
    [Dependency] private readonly IPrototypeManager _prototype = default!;
    [Dependency] private readonly IRobustRandom _random = default!;
    [Dependency] private readonly SkillsSystem _skills = default!;
    [Dependency] private readonly IGameTiming _timing = default!;

    private static readonly ProtoId<DamageGroupPrototype> BruteGroup = "Brute";
    private static readonly ProtoId<DamageGroupPrototype> BurnGroup = "Burn";
    private static readonly ProtoId<DamageTypePrototype> SlashType = "Slash";
    private static readonly EntProtoId<SkillDefinitionComponent> EnduranceSkill = "RMCSkillEndurance";

    // mixed into the seed so the split doesnt roll the same numbers the limb pick did
    private const int PlanSeedSalt = 0x2545F491;

    // every zone in order so limbs always get listed the same way on client and server and seeded rolls match
    private static readonly RMCTargetZone[] Zones = Enum.GetValues<RMCTargetZone>();

    private readonly List<RMCTargetZone> _limbs = new();
    private readonly List<RMCTargetZone> _picked = new();
    private readonly List<RMCTargetZone> _spillTargets = new();
    private readonly List<RMCTargetZone> _neighbours = new();
    private readonly HashSet<RMCTargetZone> _visited = new();
    private readonly Dictionary<RMCTargetZone, float> _weights = new();
    private readonly Stack<List<LimbChange>> _changePool = new();
    private readonly List<LimbChange> _plan = new();
    private readonly List<LimbChange> _planScratch = new();
    private readonly List<string> _lostTypes = new();

    // where limb changes get written while damage is split, null while re-syncing
    private List<LimbChange>? _changes;

    // who the plan was worked out for and when since it only counts for the damage call that made it
    private EntityUid? _planOwner;
    private GameTick _planTick;

    private EntityQuery<RMCOrganComponent> _organQuery;

    private bool _limbsCanBreak;
    private bool _organsCanBeDamaged;

    private enum LimbGroup
    {
        Brute,
        Burn,
    }

    private readonly record struct LimbChange(
        RMCTargetZone Zone,
        bool Healed,
        bool Spillover,
        FixedPoint2 Brute,
        FixedPoint2 Burn,
        FixedPoint2 IncomingBrute,
        FixedPoint2 OrganBrute);

    public override void Initialize()
    {
        _organQuery = GetEntityQuery<RMCOrganComponent>();

        SubscribeLocalEvent<RMCLimbHealthComponent, BeforeDamageChangedEvent>(OnBeforeDamageChanged);
        SubscribeLocalEvent<RMCLimbHealthComponent, DamageModifyAfterResistEvent>(OnDamageModifyAfterResist);
        SubscribeLocalEvent<RMCLimbHealthComponent, DamageChangedEvent>(OnDamageChanged);
        SubscribeLocalEvent<RMCLimbHealthComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<RMCLimbHealthComponent, BodyPartAddedEvent>(OnBodyPartAdded);
        SubscribeLocalEvent<RMCLimbHealthComponent, BodyPartRemovedEvent>(OnBodyPartRemoved);
        SubscribeLocalEvent<RMCLimbHealthComponent, RejuvenateEvent>(OnRejuvenate);

        SubscribeLocalEvent<RMCOrganComponent, OrganAddedToBodyEvent>(OnOrganAddedToBody);
        SubscribeLocalEvent<RMCOrganComponent, OrganRemovedFromBodyEvent>(OnOrganRemovedFromBody);

        Subs.CVar(_config, RMCCVars.RMCLimbsCanBreak, v => _limbsCanBreak = v, true);
        Subs.CVar(_config, RMCCVars.RMCOrgansCanBeDamaged, v => _organsCanBeDamaged = v, true);
    }

    // decides where the damage lands before armour runs so armour can read it
    private void OnBeforeDamageChanged(Entity<RMCLimbHealthComponent> ent, ref BeforeDamageChangedEvent args)
    {
        // an explicit request goes first then whatever is dealing the damage, anything else lands on a random limb
        var hit = TakeNextHit(ent) ?? AskSource(ent, args.Damage, args.Source) ?? RMCLimbHit.Random;
        hit = hit with { Zone = hit.Zone?.ToDamageZone() };

        // heals and spread damage pick their limbs when they are applied
        if (hit.Mode != RMCLimbHitMode.Spread && IsDamage(args.Damage))
        {
            var zone = PickZone(ent, hit, args.Damage, args.Source);

            // some hits like xeno slashes go somewhere else instead of losing their damage on a missing limb
            if (hit.MissingLimbZone is { } instead && IsMissing(ent.AsNullable(), zone))
                zone = instead.ToDamageZone();

            hit = hit with { Zone = zone };
        }

        ent.Comp.CurrentHit = hit;
        ent.Comp.CurrentHitTick = _timing.CurTick;
    }

    // works out where all the brute and burn ends up before the body takes it
    // whatever lands on a limb the mob no longer has or runs out of limbs to spill onto gets lost
    // and so does the half that goes to an organ instead while the rest of the hit still lands
    private void OnDamageModifyAfterResist(Entity<RMCLimbHealthComponent> ent, ref DamageModifyAfterResistEvent args)
    {
        _planOwner = null;
        if (GetCurrentHit(ent.AsNullable()) is not { } hit || !IsDamage(args.Damage))
            return;

        var (brute, burn) = GetBruteBurn(args.Damage);
        brute = FixedPoint2.Max(brute, FixedPoint2.Zero);
        burn = FixedPoint2.Max(burn, FixedPoint2.Zero);

        // seeded so a predicted hit loses the same damage on the client as on the server
        var random = GetRandom(ent, args.Damage, args.Tool, PlanSeedSalt);
        var organPenetration = GetOrganPenetration(ent, args, hit, brute);
        _plan.Clear();
        PlanDamage(ent, hit, brute, burn, true, organPenetration, _plan, ref random);
        _planOwner = ent;
        _planTick = _timing.CurTick;

        var (keptBrute, keptBurn) = SumPlan(_plan);
        if (keptBrute >= brute && keptBurn >= burn)
            return;

        // a copy so the weapon or projectile the damage came from keeps its own
        var damage = new DamageSpecifier(args.Damage);
        LoseDamage(damage, BruteGroup, brute - keptBrute);
        LoseDamage(damage, BurnGroup, burn - keptBurn);
        args.Damage = damage;
    }

    // puts the change onto the limbs then makes sure they still add up to the body
    private void OnDamageChanged(Entity<RMCLimbHealthComponent> ent, ref DamageChangedEvent args)
    {
        // the server owns the limbs and sends them out, clients also get this event when damage state arrives
        if (_net.IsClient)
            return;

        var changed = false;
        var hit = GetCurrentHit((ent, ent.Comp)) ?? RMCLimbHit.Random;
        var changes = _changePool.Count > 0 ? _changePool.Pop() : new List<LimbChange>();
        if (args.DamageDelta is { } delta)
        {
            var (brute, burn) = GetBruteBurn(delta);
            _changes = changes;

            // the damage lands where it was planned right before the body took it which leaves only heals
            if ((brute > FixedPoint2.Zero || burn > FixedPoint2.Zero) && TryTakePlan(ent))
            {
                changed |= ApplyPlan(ent, _plan);
                brute = FixedPoint2.Min(brute, FixedPoint2.Zero);
                burn = FixedPoint2.Min(burn, FixedPoint2.Zero);
            }

            changed |= ApplyChange(ent, hit, brute, burn);
            _changes = null;
        }

        // damage set directly has no delta and splitting can round, so the limbs always catch up to the body
        // this is bookkeeping rather than a hit so it raises no limb events
        var (bodyBrute, bodyBurn) = GetBruteBurn(args.Damageable.Damage);
        changed |= ApplyChange(ent,
            RMCLimbHit.Random,
            bodyBrute - SumLimbs(ent, LimbGroup.Brute),
            bodyBurn - SumLimbs(ent, LimbGroup.Burn));

        if (changed)
            Dirty(ent);

        // raised once everything is split so anything reacting never sees the limbs half done
        foreach (var change in changes)
        {
            if (TerminatingOrDeleted(ent))
                break;

            if (change.Healed)
            {
                var healed = new RMCLimbHealedEvent(change.Zone, change.Brute, change.Burn, args.Origin, args.Tool);
                RaiseLocalEvent(ent, ref healed);
            }
            else
            {
                var damaged = new RMCLimbDamagedEvent(change.Zone,
                    change.Brute,
                    change.Burn,
                    change.IncomingBrute,
                    change.OrganBrute,
                    hit,
                    change.Spillover,
                    args.Origin,
                    args.Tool);
                RaiseLocalEvent(ent, ref damaged);
            }
        }

        changes.Clear();
        _changePool.Push(changes);
    }

    // also covers the component being added to a mob that already has its body
    private void OnMapInit(Entity<RMCLimbHealthComponent> ent, ref MapInitEvent args)
    {
        UpdateBodyLimbs(ent);
    }

    private void OnBodyPartAdded(Entity<RMCLimbHealthComponent> ent, ref BodyPartAddedEvent args)
    {
        UpdateBodyLimbs(ent);
    }

    private void OnBodyPartRemoved(Entity<RMCLimbHealthComponent> ent, ref BodyPartRemovedEvent args)
    {
        UpdateBodyLimbs(ent);
    }

    private void OnOrganAddedToBody(Entity<RMCOrganComponent> ent, ref OrganAddedToBodyEvent args)
    {
        if (TryComp(args.Body, out RMCLimbHealthComponent? limbs))
            UpdateBodyLimbs((args.Body, limbs));
    }

    private void OnOrganRemovedFromBody(Entity<RMCOrganComponent> ent, ref OrganRemovedFromBodyEvent args)
    {
        if (TryComp(args.OldBody, out RMCLimbHealthComponent? limbs))
            UpdateBodyLimbs((args.OldBody, limbs));
    }

    private void OnRejuvenate(Entity<RMCLimbHealthComponent> ent, ref RejuvenateEvent args)
    {
        foreach (var zone in Zones)
        {
            SetFlags(ent, zone, RMCLimbFlags.None);
        }
    }

    // adds to an existing change for the same limb so each limb raises one event per damage change
    // a full limb the brute only passed through still gets one since bone breaks roll on everything that reached it
    private void RecordChange(
        RMCTargetZone zone,
        bool healed,
        bool spillover,
        FixedPoint2 brute,
        FixedPoint2 burn,
        FixedPoint2 incomingBrute = default,
        FixedPoint2 organBrute = default)
    {
        if (_changes == null ||
            (brute == FixedPoint2.Zero &&
             burn == FixedPoint2.Zero &&
             incomingBrute == FixedPoint2.Zero &&
             organBrute == FixedPoint2.Zero))
        {
            return;
        }

        for (var i = 0; i < _changes.Count; i++)
        {
            var change = _changes[i];
            if (change.Zone != zone || change.Healed != healed || change.Spillover != spillover)
                continue;

            _changes[i] = change with
            {
                Brute = change.Brute + brute,
                Burn = change.Burn + burn,
                IncomingBrute = change.IncomingBrute + incomingBrute,
                OrganBrute = change.OrganBrute + organBrute,
            };
            return;
        }

        _changes.Add(new LimbChange(zone, healed, spillover, brute, burn, incomingBrute, organBrute));
    }

    // the plan only counts for the damage call that made it
    private bool TryTakePlan(EntityUid ent)
    {
        if (_planOwner != ent || _planTick != _timing.CurTick)
            return false;

        _planOwner = null;
        return true;
    }

    /// <summary>
    ///     sets where the next damage on this mob lands, call it right before the damage call
    ///     it only counts for damage dealt in the same tick
    /// </summary>
    public void SetNextHit(Entity<RMCLimbHealthComponent?> ent, RMCLimbHit hit)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        ent.Comp.NextHit = hit;
        ent.Comp.NextHitTick = _timing.CurTick;
    }

    /// <summary>
    ///     where the damage being applied to this mob right now lands
    ///     only valid during the damage call including damage changed handlers, armour reads it to know which limb was hit
    ///     will not go wrong
    /// </summary>
    public RMCLimbHit? GetCurrentHit(Entity<RMCLimbHealthComponent?> ent)
    {
        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.CurrentHitTick != _timing.CurTick)
            return null;

        return ent.Comp.CurrentHit;
    }

    private RMCLimbHit? TakeNextHit(Entity<RMCLimbHealthComponent> ent)
    {
        var hit = ent.Comp.NextHit;
        ent.Comp.NextHit = null;

        // a request left over from an earlier tick never got used
        return ent.Comp.NextHitTick == _timing.CurTick ? hit : null;
    }

    /// <summary>
    ///     asks whatever is dealing the damage where on the target it lands and gives null when it doesnt say
    ///     never asks the target itself
    /// </summary>
    public RMCLimbHit? AskSource(EntityUid target, DamageSpecifier damage, EntityUid? source)
    {
        // never ask the mob itself
        if (source is not { } sourceUid || sourceUid == target || TerminatingOrDeleted(sourceUid))
            return null;

        var ev = new RMCGetLimbHitEvent(target, damage);
        RaiseLocalEvent(sourceUid, ref ev);
        return ev.Hit;
    }

    // the aimed limb by its aim chance otherwise a random other limb picked the way the hit mode says, like cm13's rand_zone
    private RMCTargetZone PickZone(Entity<RMCLimbHealthComponent> ent, RMCLimbHit hit, DamageSpecifier damage, EntityUid? source)
    {
        // the hit can land on a limb the mob no longer has and whatever lands there gets lost
        FillWeights(ent, hit.Mode, true);
        var random = GetRandom(ent, damage, source);
        if (hit.Zone is { } zone)
        {
            if (_limbs.Contains(zone) && NextFloat(ref random) < hit.AimChance)
                return zone;

            _weights.Remove(zone);
        }

        // the aimed limb is the only one left so it lands there anyway
        if (_weights.Count == 0)
            return hit.Zone is { } aimed && _limbs.Contains(aimed) ? aimed : RMCTargetZone.Chest;

        return PickWeighted(NextFloat(ref random));
    }

    /// <summary>
    ///     picks any limb weighted by its size missing limbs included and the same seed always picks the same limb
    ///     mobs without limb health pick from the human limbs
    ///     the excluded limb never gets picked and eyes or mouth exclude the head
    /// </summary>
    public RMCTargetZone PickWeightedZone(Entity<RMCLimbHealthComponent?> ent, long seed, RMCTargetZone? exclude = null)
    {
        var definitions = Resolve(ent, ref ent.Comp, false)
            ? ent.Comp.Definitions
            : RMCLimbHealthComponent.DefaultDefinitions;

        exclude = exclude?.ToDamageZone();
        _weights.Clear();
        foreach (var zone in Zones)
        {
            if (zone != exclude && definitions.TryGetValue(zone, out var definition) && definition.HitWeight > 0)
                _weights[zone] = definition.HitWeight;
        }

        if (_weights.Count == 0)
            return RMCTargetZone.Chest;

        var random = new SplitMix64(seed);
        return PickWeighted(NextFloat(ref random));
    }

    // a random limb the mob still has picked the way the hit mode says
    private RMCTargetZone RandomLimb(Entity<RMCLimbHealthComponent> ent, RMCLimbHitMode mode, ref SplitMix64 random)
    {
        FillWeights(ent, mode);
        return _weights.Count == 0 ? RMCTargetZone.Chest : PickWeighted(NextFloat(ref random));
    }

    // picks a limb from _weights with a roll from 0 up to 1 without allocating anything
    private RMCTargetZone PickWeighted(float roll)
    {
        var total = 0f;
        foreach (var weight in _weights.Values)
        {
            total += weight;
        }

        var target = roll * total;
        var accumulated = 0f;
        var last = RMCTargetZone.Chest;
        foreach (var (zone, weight) in _weights)
        {
            accumulated += weight;
            if (accumulated >= target)
                return zone;

            last = zone;
        }

        // float rounding can leave the roll a sliver past the last limb
        return last;
    }

    // fills _limbs with the limbs the hit can land on and _weights with how likely the hit lands on each
    // missing limbs only count when whatever lands on them gets thrown away
    private void FillWeights(Entity<RMCLimbHealthComponent> ent, RMCLimbHitMode mode, bool includeMissing = false)
    {
        if (includeMissing)
            GetAllLimbs(ent, _limbs);
        else
            GetPresentOrAllLimbs(ent, _limbs);

        _weights.Clear();
        foreach (var limb in _limbs)
        {
            if (!ent.Comp.Definitions.TryGetValue(limb, out var definition))
                continue;

            var weight = mode switch
            {
                // cm13's explosions focus on any limb
                RMCLimbHitMode.Explosion => 1f,
                RMCLimbHitMode.AnyLimb => IsAtMax(ent, limb) ? 0f : 1f,
                _ => definition.HitWeight,
            };

            if (weight > 0)
                _weights[limb] = weight;
        }

        // every limb is at max so any limb has to do
        if (_weights.Count == 0 && mode == RMCLimbHitMode.AnyLimb)
        {
            foreach (var limb in _limbs)
            {
                _weights[limb] = 1f;
            }
        }
    }

    // looks through the body for the limbs it still has and which of them have an organ inside that can be hurt
    // which only happens when a part or organ is put in or taken out
    private void UpdateBodyLimbs(Entity<RMCLimbHealthComponent> ent)
    {
        // clients dont always know another mobs body parts so they only ever get it from the server
        if (_net.IsClient || TerminatingOrDeleted(ent) || !TryComp(ent, out BodyComponent? body))
            return;

        ushort present = 0;
        ushort organs = 0;
        foreach (var part in _body.GetBodyChildren(ent, body))
        {
            if (part.Component.PartType.ToZone(part.Component.Symmetry) is not { } zone)
                continue;

            present |= ZoneBit(zone);
            if (HasOrgan(part))
                organs |= ZoneBit(zone);
        }

        if (ent.Comp.PresentLimbs == present && ent.Comp.OrganLimbs == organs)
            return;

        var lost = (ushort) (ent.Comp.PresentLimbs & ~present);
        ent.Comp.PresentLimbs = present;
        ent.Comp.OrganLimbs = organs;
        Dirty(ent);

        // a limb that comes off takes its broken bone and splint with it
        foreach (var zone in Zones)
        {
            if (IsPresent(lost, zone))
                SetFlags(ent, zone, RMCLimbFlags.None);
        }
    }

    private bool HasOrgan((EntityUid Id, BodyPartComponent Component) part)
    {
        foreach (var organ in _body.GetPartOrgans(part.Id, part.Component))
        {
            if (_organQuery.HasComp(organ.Id))
                return true;
        }

        return false;
    }

    private void GetPresentOrAllLimbs(Entity<RMCLimbHealthComponent> ent, List<RMCTargetZone> limbs)
    {
        GetPresentLimbs(ent.AsNullable(), limbs);
        if (limbs.Count > 0)
            return;

        // nothing recorded yet so every limb is the best guess
        GetAllLimbs(ent, limbs);
    }

    // every limb the mob is built with whether it still has it or not
    private static void GetAllLimbs(Entity<RMCLimbHealthComponent> ent, List<RMCTargetZone> limbs)
    {
        limbs.Clear();
        foreach (var zone in Zones)
        {
            if (ent.Comp.Definitions.ContainsKey(zone))
                limbs.Add(zone);
        }
    }

    // seeded the same on client and server so predicted hits roll the same limb
    private SplitMix64 GetRandom(EntityUid target, DamageSpecifier damage, EntityUid? source, int salt = 0)
    {
        var sourceId = TryGetNetEntity(source, out var sourceNet) ? sourceNet.Value.Id : 0;
        var seed = unchecked(
            (int)_timing.CurTick.Value * 397 ^
            GetNetEntity(target).Id * 31 ^
            sourceId * 17 ^
            damage.GetTotal().Value ^
            salt);

        return new SplitMix64(seed);
    }

    // a roll from 0 up to 1 off the top 24 bits since thats all the precision a float has
    private static float NextFloat(ref SplitMix64 random)
    {
        return unchecked((ulong) random.Next() >> 40) / (float) (1 << 24);
    }

    // a seeded pick from a list that isnt empty
    private static int NextIndex(ref SplitMix64 random, int count)
    {
        return Math.Min((int) (NextFloat(ref random) * count), count - 1);
    }

    // damage lands brute and burn together so they fill and spill over the same limbs, heals come off each on its own
    private bool ApplyChange(Entity<RMCLimbHealthComponent> ent, RMCLimbHit hit, FixedPoint2 brute, FixedPoint2 burn)
    {
        var damageBrute = FixedPoint2.Max(brute, FixedPoint2.Zero);
        var damageBurn = FixedPoint2.Max(burn, FixedPoint2.Zero);
        if (damageBrute > FixedPoint2.Zero || damageBurn > FixedPoint2.Zero)
            DamageLimbs(ent, hit, damageBrute, damageBurn);

        if (brute < FixedPoint2.Zero)
            HealLimbs(ent, hit, LimbGroup.Brute, -brute);

        if (burn < FixedPoint2.Zero)
            HealLimbs(ent, hit, LimbGroup.Burn, -burn);

        return brute != FixedPoint2.Zero || burn != FixedPoint2.Zero;
    }

    // damage the body already took without a plan for it so none of it can be lost or go to an organ
    private void DamageLimbs(Entity<RMCLimbHealthComponent> ent, RMCLimbHit hit, FixedPoint2 brute, FixedPoint2 burn)
    {
        var random = new SplitMix64(_random.Next());
        _planScratch.Clear();
        PlanDamage(ent, hit, brute, burn, false, null, _planScratch, ref random);
        ApplyPlan(ent, _planScratch);
    }

    // works out where damage lands on the limbs without touching them yet
    // when it can be lost whatever lands on a missing limb or has nowhere left to spill gets left out
    // organ penetration is how much internal armour the hit gets past to hurt an organ or null when it cant hurt organs
    private void PlanDamage(
        Entity<RMCLimbHealthComponent> ent,
        RMCLimbHit hit,
        FixedPoint2 brute,
        FixedPoint2 burn,
        bool canLose,
        int? organPenetration,
        List<LimbChange> plan,
        ref SplitMix64 random)
    {
        switch (hit.Mode)
        {
            case RMCLimbHitMode.Spread:
                PlanSpread(ent, brute, burn, hit.SpreadChance, canLose, organPenetration, plan, ref random);
                break;
            case RMCLimbHitMode.Explosion:
                PlanExplosion(ent, GetLandingZone(ent, hit, canLose, ref random), brute, burn, canLose, organPenetration, plan, ref random);
                break;
            default:
                PlanLimb(ent, GetLandingZone(ent, hit, canLose, ref random), brute, burn, canLose, organPenetration, plan, ref random);
                break;
        }
    }

    // the limb the hit was picked to land on or a random limb the mob still has when there isnt one or it cant be lost
    private RMCTargetZone GetLandingZone(Entity<RMCLimbHealthComponent> ent, RMCLimbHit hit, bool canLose, ref SplitMix64 random)
    {
        if (hit.Zone is { } zone && (canLose || !IsMissing(ent.AsNullable(), zone)))
            return zone;

        return RandomLimb(ent, hit.Mode, ref random);
    }

    // the limbs damage can land on with missing ones too when whatever lands on them gets lost
    private void GetLandableLimbs(Entity<RMCLimbHealthComponent> ent, bool canLose, List<RMCTargetZone> limbs)
    {
        if (canLose)
            GetAllLimbs(ent, limbs);
        else
            GetPresentOrAllLimbs(ent, limbs);
    }

    // every limb that isn't at max has a chance to take an equal share
    private void PlanSpread(
        Entity<RMCLimbHealthComponent> ent,
        FixedPoint2 brute,
        FixedPoint2 burn,
        float chance,
        bool canLose,
        int? organPenetration,
        List<LimbChange> plan,
        ref SplitMix64 random)
    {
        GetLandableLimbs(ent, canLose, _limbs);
        _picked.Clear();
        foreach (var limb in _limbs)
        {
            if (!IsAtMax(ent, limb) && NextFloat(ref random) < chance)
                _picked.Add(limb);
        }

        if (_picked.Count == 0)
        {
            // nothing rolled in so none of it lands
            if (canLose)
                return;

            // but the body already took it so it still has to land somewhere
            _picked.AddRange(_limbs);
            if (_picked.Count == 0)
                return;
        }

        var shareBrute = brute / _picked.Count;
        var shareBurn = burn / _picked.Count;
        for (var i = 0; i < _picked.Count; i++)
        {
            // the last limb takes what rounding left over so the total stays exact
            var last = i == _picked.Count - 1;
            var partBrute = last ? brute - shareBrute * (_picked.Count - 1) : shareBrute;
            var partBurn = last ? burn - shareBurn * (_picked.Count - 1) : shareBurn;
            PlanLimb(ent, _picked[i], partBrute, partBurn, canLose, organPenetration, plan, ref random);
        }
    }

    // half on one limb then each limb's explosion weight of the other half on top
    // so the focus limb gets 1 part and every limb its weight in parts, mostly the chest abdomen and head
    private void PlanExplosion(
        Entity<RMCLimbHealthComponent> ent,
        RMCTargetZone focus,
        FixedPoint2 brute,
        FixedPoint2 burn,
        bool canLose,
        int? organPenetration,
        List<LimbChange> plan,
        ref SplitMix64 random)
    {
        GetLandableLimbs(ent, canLose, _limbs);
        var total = 0f;
        foreach (var limb in _limbs)
        {
            total += ent.Comp.Definitions.GetValueOrDefault(limb).ExplosionWeight;
        }

        var focusedBrute = brute / (1 + total);
        var focusedBurn = burn / (1 + total);
        PlanLimb(ent, focus, focusedBrute, focusedBurn, canLose, organPenetration, plan, ref random);

        var restBrute = brute - focusedBrute;
        var restBurn = burn - focusedBurn;
        if (total <= 0)
        {
            PlanLimb(ent, focus, restBrute, restBurn, canLose, organPenetration, plan, ref random);
            return;
        }

        var givenBrute = FixedPoint2.Zero;
        var givenBurn = FixedPoint2.Zero;
        for (var i = 0; i < _limbs.Count; i++)
        {
            var share = ent.Comp.Definitions.GetValueOrDefault(_limbs[i]).ExplosionWeight / total;
            var last = i == _limbs.Count - 1;
            var partBrute = last ? restBrute - givenBrute : restBrute * share;
            var partBurn = last ? restBurn - givenBurn : restBurn * share;
            givenBrute += partBrute;
            givenBurn += partBurn;
            PlanLimb(ent, _limbs[i], partBrute, partBurn, canLose, organPenetration, plan, ref random);
        }
    }

    private void HealLimbs(Entity<RMCLimbHealthComponent> ent, RMCLimbHit hit, LimbGroup group, FixedPoint2 amount)
    {
        // a heal aimed at one limb starts there
        if (hit.Mode == RMCLimbHitMode.Limb && hit.Zone is { } zone)
            amount -= HealLimb(ent, zone, group, amount);

        // whatever is left comes off damaged limbs one random limb at a time like cm13's heal_overall_damage
        while (amount > FixedPoint2.Zero && TryPickDamagedLimb(ent, group, out var limb))
        {
            amount -= HealLimb(ent, limb, group, amount);
        }
    }

    private FixedPoint2 HealLimb(Entity<RMCLimbHealthComponent> ent, RMCTargetZone zone, LimbGroup group, FixedPoint2 amount)
    {
        var limb = ent.Comp.Limbs.GetValueOrDefault(zone);
        var healed = FixedPoint2.Min(GetGroup(limb, group), amount);
        if (healed > FixedPoint2.Zero)
        {
            SetLimb(ent, zone, WithGroup(limb, group, GetGroup(limb, group) - healed));
            RecordChange(zone,
                true,
                false,
                group == LimbGroup.Brute ? healed : FixedPoint2.Zero,
                group == LimbGroup.Burn ? healed : FixedPoint2.Zero);
        }

        return healed;
    }

    private void GetDamagedLimbs(Entity<RMCLimbHealthComponent> ent, LimbGroup group, List<RMCTargetZone> limbs)
    {
        limbs.Clear();
        foreach (var (zone, limb) in ent.Comp.Limbs)
        {
            if (GetGroup(limb, group) > FixedPoint2.Zero)
                limbs.Add(zone);
        }
    }

    private bool TryPickDamagedLimb(Entity<RMCLimbHealthComponent> ent, LimbGroup group, out RMCTargetZone zone)
    {
        GetDamagedLimbs(ent, group, _picked);
        if (_picked.Count == 0)
        {
            zone = default;
            return false;
        }

        zone = _random.Pick(_picked);
        return true;
    }

    // fills the limb up to its max brute first then burn and passes what doesn't fit on to a neighbouring limb
    // when an organ inside gets hit half the brute goes to it instead and only the other half fills and spills
    private void PlanLimb(
        Entity<RMCLimbHealthComponent> ent,
        RMCTargetZone zone,
        FixedPoint2 brute,
        FixedPoint2 burn,
        bool canLose,
        int? organPenetration,
        List<LimbChange> plan,
        ref SplitMix64 random)
    {
        _visited.Clear();
        var spillover = false;
        while (true)
        {
            // whatever reaches a limb the mob no longer has is lost
            if (canLose && IsMissing(ent.AsNullable(), zone))
                return;

            var limb = GetPlannedLimb(ent, zone, plan);
            var organBrute = organPenetration is { } penetration
                ? RollOrganHit(ent, zone, brute, limb.Brute, penetration, ref random)
                : FixedPoint2.Zero;
            brute -= organBrute;

            // with limbs unable to break they just keep taking damage past their max
            if (!_limbsCanBreak || !ent.Comp.Definitions.TryGetValue(zone, out var definition))
            {
                plan.Add(new LimbChange(zone, false, spillover, brute, burn, brute, organBrute));
                return;
            }

            var incomingBrute = brute;
            var room = FixedPoint2.Max(FixedPoint2.Zero, definition.MaxHealth - limb.Brute - limb.Burn);
            var fitBrute = FixedPoint2.Min(brute, room);
            var fitBurn = FixedPoint2.Min(burn, room - fitBrute);
            brute -= fitBrute;
            burn -= fitBurn;

            _visited.Add(zone);
            var overflow = brute > FixedPoint2.Zero || burn > FixedPoint2.Zero;

            // TODO what spills over gets cut again by however much more armour the next limb has than this one
            // needs armour read per limb
            if (overflow && TryPickSpillover(ent, zone, canLose, ref random, out var next))
            {
                plan.Add(new LimbChange(zone, false, spillover, fitBrute, fitBurn, incomingBrute, organBrute));
                zone = next;
                spillover = true;
                continue;
            }

            // nowhere left to spill so the rest is lost unless the body already took it and then it stays here
            if (canLose)
                plan.Add(new LimbChange(zone, false, spillover, fitBrute, fitBurn, incomingBrute, organBrute));
            else
                plan.Add(new LimbChange(zone, false, spillover, fitBrute + brute, fitBurn + burn, incomingBrute, organBrute));

            return;
        }
    }

    // how much internal armour the hit gets past when it tries to hurt an organ or null when it cant hurt any
    // shots and explosions from the mobs own side never hurt organs and slashes count as sharp
    private int? GetOrganPenetration(
        Entity<RMCLimbHealthComponent> ent,
        DamageModifyAfterResistEvent args,
        RMCLimbHit hit,
        FixedPoint2 brute)
    {
        if (!_organsCanBeDamaged ||
            ent.Comp.OrganLimbs == 0 ||
            brute <= FixedPoint2.Zero ||
            IsFriendlyFire(ent, args.Origin, args.Tool, hit))
        {
            return null;
        }

        // TODO RMC14 melee armour can turn a blade aside so it stops counting as sharp
        var sharp = args.Damage.DamageDict.TryGetValue(SlashType, out var slash) && slash > FixedPoint2.Zero;
        return sharp ? ent.Comp.SharpOrganPenetration : 0;
    }

    // only shots and explosions keep track of who they came from so only those count as friendly fire
    private bool IsFriendlyFire(EntityUid target, EntityUid? origin, EntityUid? tool, RMCLimbHit hit)
    {
        if (origin is not { } attacker || TerminatingOrDeleted(attacker))
            return false;

        if (hit.Mode != RMCLimbHitMode.Explosion && !HasComp<ProjectileComponent>(tool))
            return false;

        return _gunIFF.HaveCommonFaction(attacker, target);
    }

    // a hit on a limb with organs inside can hurt one of them
    // the harder the hit and the more brute the limb already had the likelier it is
    // gives the half of the brute that goes to the organ instead of the limb
    private FixedPoint2 RollOrganHit(
        Entity<RMCLimbHealthComponent> ent,
        RMCTargetZone zone,
        FixedPoint2 brute,
        FixedPoint2 bruteBefore,
        int penetration,
        ref SplitMix64 random)
    {
        if (brute <= FixedPoint2.Zero || !IsPresent(ent.Comp.OrganLimbs, zone))
            return FixedPoint2.Zero;

        // armour only ever lowers the chance so a roll that misses even without armour never needs to look it up
        var roll = NextFloat(ref random);
        var fromBrute = bruteBefore.Double() * ent.Comp.OrganHitChancePerBrute;
        if (roll >= brute.Double() * ent.Comp.OrganHitChancePerDamage + fromBrute)
            return FixedPoint2.Zero;

        var damage = ReduceInternalDamage(ent.AsNullable(), zone, brute.Double(), bruteBefore, penetration);
        return roll < damage * ent.Comp.OrganHitChancePerDamage + fromBrute ? brute / 2 : FixedPoint2.Zero;
    }

    // a random neighbour the damage hasn't passed through yet, either the limb this one hangs off or one hanging off it
    // missing neighbours count too when whatever spills onto them gets lost
    private bool TryPickSpillover(
        Entity<RMCLimbHealthComponent> ent,
        RMCTargetZone zone,
        bool canLose,
        ref SplitMix64 random,
        out RMCTargetZone next)
    {
        GetLandableLimbs(ent, canLose, _spillTargets);
        ent.Comp.Definitions.TryGetValue(zone, out var current);

        _neighbours.Clear();
        foreach (var limb in _spillTargets)
        {
            if (_visited.Contains(limb) || !ent.Comp.Definitions.TryGetValue(limb, out var definition))
                continue;

            if (current.Parent == limb || definition.Parent == zone)
                _neighbours.Add(limb);
        }

        if (_neighbours.Count == 0)
        {
            next = default;
            return false;
        }

        next = _neighbours[NextIndex(ref random, _neighbours.Count)];
        return true;
    }

    // puts planned damage on the limbs and records it so each limb raises its event once everything is on
    private bool ApplyPlan(Entity<RMCLimbHealthComponent> ent, List<LimbChange> plan)
    {
        var changed = false;
        foreach (var change in plan)
        {
            var limb = ent.Comp.Limbs.GetValueOrDefault(change.Zone);
            SetLimb(ent, change.Zone, limb with { Brute = limb.Brute + change.Brute, Burn = limb.Burn + change.Burn });
            RecordChange(change.Zone, false, change.Spillover, change.Brute, change.Burn, change.IncomingBrute, change.OrganBrute);
            changed |= change.Brute != FixedPoint2.Zero || change.Burn != FixedPoint2.Zero;
        }

        return changed;
    }

    // the limb with whatever the plan already put on it
    private static RMCLimb GetPlannedLimb(Entity<RMCLimbHealthComponent> ent, RMCTargetZone zone, List<LimbChange> plan)
    {
        var limb = ent.Comp.Limbs.GetValueOrDefault(zone);
        foreach (var change in plan)
        {
            if (change.Zone == zone)
                limb = limb with { Brute = limb.Brute + change.Brute, Burn = limb.Burn + change.Burn };
        }

        return limb;
    }

    private static (FixedPoint2 Brute, FixedPoint2 Burn) SumPlan(List<LimbChange> plan)
    {
        var brute = FixedPoint2.Zero;
        var burn = FixedPoint2.Zero;
        foreach (var change in plan)
        {
            brute += change.Brute;
            burn += change.Burn;
        }

        return (brute, burn);
    }

    // a limb with no damage and no flags drops its entry so healthy limbs never get sent to clients
    private static void SetLimb(Entity<RMCLimbHealthComponent> ent, RMCTargetZone zone, RMCLimb limb)
    {
        if (limb.Brute == FixedPoint2.Zero && limb.Burn == FixedPoint2.Zero && limb.Flags == RMCLimbFlags.None)
            ent.Comp.Limbs.Remove(zone);
        else
            ent.Comp.Limbs[zone] = limb;
    }

    // writes the flags on one limb and lets anything that cares know they changed
    private bool SetFlags(Entity<RMCLimbHealthComponent> ent, RMCTargetZone zone, RMCLimbFlags flags)
    {
        var limb = ent.Comp.Limbs.GetValueOrDefault(zone);
        if (limb.Flags == flags)
            return false;

        SetLimb(ent, zone, limb with { Flags = flags });
        Dirty(ent);

        var ev = new RMCLimbFlagsChangedEvent(zone, limb.Flags, flags);
        RaiseLocalEvent(ent, ref ev);
        return true;
    }

    private FixedPoint2 SumLimbs(Entity<RMCLimbHealthComponent> ent, LimbGroup group)
    {
        var total = FixedPoint2.Zero;
        foreach (var limb in ent.Comp.Limbs.Values)
        {
            total += GetGroup(limb, group);
        }

        return total;
    }

    private static ushort ZoneBit(RMCTargetZone zone)
    {
        return (ushort) (1 << (int) zone);
    }

    private static bool IsPresent(ushort present, RMCTargetZone zone)
    {
        return (present & ZoneBit(zone)) != 0;
    }

    // a limb the mob no longer has holds nothing so it never counts as full
    private static bool IsAtMax(Entity<RMCLimbHealthComponent> ent, RMCTargetZone zone)
    {
        if (ent.Comp.PresentLimbs != 0 && !IsPresent(ent.Comp.PresentLimbs, zone))
            return false;

        var limb = ent.Comp.Limbs.GetValueOrDefault(zone);
        return ent.Comp.Definitions.TryGetValue(zone, out var definition) &&
               limb.Brute + limb.Burn >= definition.MaxHealth;
    }

    private static FixedPoint2 GetGroup(RMCLimb limb, LimbGroup group)
    {
        return group == LimbGroup.Burn ? limb.Burn : limb.Brute;
    }

    private static RMCLimb WithGroup(RMCLimb limb, LimbGroup group, FixedPoint2 value)
    {
        return group == LimbGroup.Burn ? limb with { Burn = value } : limb with { Brute = value };
    }

    // whether this adds brute or burn rather than healing it or only touching other damage types
    private bool IsDamage(DamageSpecifier damage)
    {
        var (brute, burn) = GetBruteBurn(damage);
        return brute > 0 || burn > 0;
    }

    // takes the lost amount off what a damage group adds shared out by how much each of its types adds
    // heals in the group are left alone
    private void LoseDamage(DamageSpecifier damage, ProtoId<DamageGroupPrototype> group, FixedPoint2 lost)
    {
        if (lost <= FixedPoint2.Zero)
            return;

        _lostTypes.Clear();
        var added = FixedPoint2.Zero;
        foreach (var type in _prototype.Index(group).DamageTypes)
        {
            if (!damage.DamageDict.TryGetValue(type, out var amount) || amount <= FixedPoint2.Zero)
                continue;

            _lostTypes.Add(type);
            added += amount;
        }

        if (added <= FixedPoint2.Zero)
            return;

        var kept = FixedPoint2.Max(added - lost, FixedPoint2.Zero);
        var given = FixedPoint2.Zero;
        for (var i = 0; i < _lostTypes.Count; i++)
        {
            var type = _lostTypes[i];

            // the last type takes what rounding left over so it adds up exactly
            var share = i == _lostTypes.Count - 1
                ? kept - given
                : damage.DamageDict[type] * (kept.Float() / added.Float());

            given += share;
            if (share > FixedPoint2.Zero)
                damage.DamageDict[type] = share;
            else
                damage.DamageDict.Remove(type);
        }
    }

    public (FixedPoint2 Brute, FixedPoint2 Burn) GetBruteBurn(DamageSpecifier damage)
    {
        damage.TryGetDamageInGroup(_prototype.Index(BruteGroup), out var brute);
        damage.TryGetDamageInGroup(_prototype.Index(BurnGroup), out var burn);
        return (brute, burn);
    }

    /// <summary>
    ///     the damage and flags on a limb with eyes and mouth counting as the head
    /// </summary>
    public RMCLimb GetLimb(Entity<RMCLimbHealthComponent?> ent, RMCTargetZone zone)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return default;

        return ent.Comp.Limbs.GetValueOrDefault(zone.ToDamageZone());
    }

    /// <summary>
    ///     whether a limb has every one of these flags with eyes and mouth counting as the head
    /// </summary>
    public bool HasLimbFlags(Entity<RMCLimbHealthComponent?> ent, RMCTargetZone zone, RMCLimbFlags flags)
    {
        return GetLimb(ent, zone).Flags.HasFlag(flags);
    }

    /// <summary>
    ///     turns these flags on for a limb with eyes and mouth counting as the head,
    ///     a nanosplint is still a splint so nanosplinted turns splinted on too,
    ///     gives false when they were all on already or the mob doesnt have that limb
    /// </summary>
    public bool AddLimbFlags(Entity<RMCLimbHealthComponent?> ent, RMCTargetZone zone, RMCLimbFlags flags)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        zone = zone.ToDamageZone();
        if (!ent.Comp.Definitions.ContainsKey(zone) || IsMissing(ent, zone))
            return false;

        if (flags.HasFlag(RMCLimbFlags.Nanosplinted))
            flags |= RMCLimbFlags.Splinted;

        return SetFlags((ent, ent.Comp), zone, ent.Comp.Limbs.GetValueOrDefault(zone).Flags | flags);
    }

    /// <summary>
    ///     turns these flags off for a limb with eyes and mouth counting as the head,
    ///     taking the splint off takes a nanosplint with it,
    ///     gives false when none of them were on
    /// </summary>
    public bool RemoveLimbFlags(Entity<RMCLimbHealthComponent?> ent, RMCTargetZone zone, RMCLimbFlags flags)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (flags.HasFlag(RMCLimbFlags.Splinted))
            flags |= RMCLimbFlags.Nanosplinted;

        zone = zone.ToDamageZone();
        return SetFlags((ent, ent.Comp), zone, ent.Comp.Limbs.GetValueOrDefault(zone).Flags & ~flags);
    }

    /// <summary>
    ///     fills the list with every limb that has all of these flags in zone order
    /// </summary>
    public void GetLimbsWithFlags(Entity<RMCLimbHealthComponent?> ent, RMCLimbFlags flags, List<RMCTargetZone> limbs)
    {
        limbs.Clear();
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        foreach (var zone in Zones)
        {
            if (ent.Comp.Limbs.TryGetValue(zone, out var limb) && limb.Flags.HasFlag(flags))
                limbs.Add(zone);
        }
    }

    /// <summary>
    ///     the internal armour on a limb from whatever is worn over it plus some for each endurance level,
    ///     eyes and mouth count as the head
    /// </summary>
    public int GetInternalArmor(Entity<RMCLimbHealthComponent?> ent, RMCTargetZone zone)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return 0;

        var ev = new CMGetArmorEvent(GetArmorSlots(zone.ToDamageZone()));
        RaiseLocalEvent(ent, ref ev);
        return ev.InternalDamage + _skills.GetSkill(ent.Owner, EnduranceSkill) * ent.Comp.InternalArmorPerEndurance;
    }

    /// <summary>
    ///     how much of a hit gets past the internal armour on a limb to break a bone or hurt whats inside,
    ///     each step of armour cuts the hit a bit and whatever is left under the armour gets stopped completely,
    ///     the armour gets weaker the more brute the limb had before the hit so a hurt limb breaks easier
    /// </summary>
    /// <param name="damage">the hit after whatever scaling the caller wants</param>
    /// <param name="bruteBefore">the brute on the limb before this hit landed</param>
    /// <param name="penetration">how much of the internal armour the hit ignores</param>
    public double ReduceInternalDamage(
        Entity<RMCLimbHealthComponent?> ent,
        RMCTargetZone zone,
        double damage,
        FixedPoint2 bruteBefore,
        int penetration = 0)
    {
        if (damage <= 0)
            return 0;

        if (!Resolve(ent, ref ent.Comp, false))
            return damage;

        zone = zone.ToDamageZone();
        var armor = GetInternalArmor(ent, zone) - penetration;
        if (armor <= 0)
            return damage;

        var integrity = 1.0;
        if (ent.Comp.Definitions.TryGetValue(zone, out var definition) && definition.MaxHealth > FixedPoint2.Zero)
            integrity = Math.Clamp((definition.MaxHealth - bruteBefore).Double() / definition.MaxHealth.Double(), 0, 1);

        damage /= Math.Pow(1 + ent.Comp.InternalArmorStepStrength * integrity, (double) armor / ent.Comp.InternalArmorStep);
        return damage < armor * integrity ? 0 : damage;
    }

    // what is worn over each limb
    // TODO RMC14 go by what the armour says it covers instead of by slot
    private static SlotFlags GetArmorSlots(RMCTargetZone zone)
    {
        return zone switch
        {
            RMCTargetZone.Head => SlotFlags.HEAD,
            RMCTargetZone.LeftHand or RMCTargetZone.RightHand => SlotFlags.GLOVES,
            RMCTargetZone.LeftFoot or RMCTargetZone.RightFoot => SlotFlags.FEET,
            _ => SlotFlags.OUTERCLOTHING | SlotFlags.INNERCLOTHING,
        };
    }

    public bool TryGetDefinition(Entity<RMCLimbHealthComponent?> ent, RMCTargetZone zone, out RMCLimbDefinition definition)
    {
        definition = default;
        return Resolve(ent, ref ent.Comp, false) &&
               ent.Comp.Definitions.TryGetValue(zone.ToDamageZone(), out definition);
    }

    /// <summary>
    ///     the limb this one hangs off, null for the chest
    /// </summary>
    public RMCTargetZone? GetParent(Entity<RMCLimbHealthComponent?> ent, RMCTargetZone zone)
    {
        return TryGetDefinition(ent, zone, out var definition) ? definition.Parent : null;
    }

    /// <summary>
    ///     the limbs that hang off this one
    /// </summary>
    public void GetChildren(Entity<RMCLimbHealthComponent?> ent, RMCTargetZone zone, List<RMCTargetZone> children)
    {
        children.Clear();
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        zone = zone.ToDamageZone();
        foreach (var (child, definition) in ent.Comp.Definitions)
        {
            if (definition.Parent == zone)
                children.Add(child);
        }
    }

    /// <summary>
    ///     whether the mob still has the body part for this limb, a missing part means a missing limb
    /// </summary>
    public bool HasLimb(Entity<RMCLimbHealthComponent?> ent, RMCTargetZone zone)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        zone = zone.ToDamageZone();
        return ent.Comp.Definitions.ContainsKey(zone) && IsPresent(ent.Comp.PresentLimbs, zone);
    }

    /// <summary>
    ///     whether the mob has lost the body part for this limb with eyes and mouth counting as the head
    ///     always false for mobs that dont track limbs or whose body the server hasnt read yet
    /// </summary>
    public bool IsMissing(Entity<RMCLimbHealthComponent?> ent, RMCTargetZone zone)
    {
        if (!Resolve(ent, ref ent.Comp, false) || ent.Comp.PresentLimbs == 0)
            return false;

        zone = zone.ToDamageZone();
        return ent.Comp.Definitions.ContainsKey(zone) && !IsPresent(ent.Comp.PresentLimbs, zone);
    }

    public bool HasOrgans(Entity<RMCLimbHealthComponent?> ent, RMCTargetZone zone)
    {
        return Resolve(ent, ref ent.Comp, false) && IsPresent(ent.Comp.OrganLimbs, zone.ToDamageZone());
    }

    /// <summary>
    ///     every limb the mob still has in zone order
    /// </summary>
    public void GetPresentLimbs(Entity<RMCLimbHealthComponent?> ent, List<RMCTargetZone> limbs)
    {
        limbs.Clear();
        if (!Resolve(ent, ref ent.Comp, false))
            return;

        foreach (var zone in Zones)
        {
            if (ent.Comp.Definitions.ContainsKey(zone) && IsPresent(ent.Comp.PresentLimbs, zone))
                limbs.Add(zone);
        }
    }
}
