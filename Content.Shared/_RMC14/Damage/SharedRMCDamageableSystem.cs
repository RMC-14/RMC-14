using System.Diagnostics.CodeAnalysis;
using Content.Shared._RMC14.Armor;
using Content.Shared._RMC14.Entrenching;
using Content.Shared._RMC14.Map;
using Content.Shared._RMC14.Marines.Orders;
using Content.Shared._RMC14.Pulling;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Construction.Nest;
using Content.Shared._RMC14.Xenonids.Devour;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Parasite;
using Content.Shared._RMC14.Xenonids.Pheromones;
using Content.Shared.Armor;
using Content.Shared.Blocking;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Radiation.Events;
using Content.Shared.Silicons.Borgs;
using Content.Shared.StatusEffect;
using Content.Shared.Vehicle.Components;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Damage;

public abstract partial class SharedRMCDamageableSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityWhitelistSystem _entityWhitelist = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _mobThresholds = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private RMCMapSystem _rmcMap = default!;
    [Dependency] private RMCPullingSystem _rmcPulling = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    private static readonly ProtoId<DamageGroupPrototype> BruteGroup = "Brute";
    private static readonly ProtoId<DamageGroupPrototype> BurnGroup = "Burn";

    private static readonly ProtoId<DamageTypePrototype> LethalDamageType = "Asphyxiation";
    private readonly HashSet<ProtoId<DamageTypePrototype>> _bruteTypes = new();
    private readonly HashSet<ProtoId<DamageTypePrototype>> _burnTypes = new();
    private readonly List<string> _types = [];

    private EntityQuery<BarricadeComponent> _barricadeQuery;
    private EntityQuery<DamageableComponent> _damageableQuery;
    private EntityQuery<DamageOverTimeComponent> _damageOverTimeQuery;
    private EntityQuery<MobStateComponent> _mobStateQuery;
    private EntityQuery<VictimInfectedComponent> _victimInfectedQuery;
    private EntityQuery<XenoNestedComponent> _xenoNestedQuery;

    private DamageSpecifier _mergedDamage = new DamageSpecifier();
    private DamageSpecifier _mergedArmorPiercingDamage = new DamageSpecifier();
    private HashSet<ProtoId<EmotePrototype>> _mergedEmotes = new HashSet<ProtoId<EmotePrototype>>();
    private HashSet<string> _mergedPopups = new HashSet<string>();
    private List<SoundSpecifier> _collectedSounds = new List<SoundSpecifier>();

    public override void Initialize()
    {
        _barricadeQuery = GetEntityQuery<BarricadeComponent>();
        _damageableQuery = GetEntityQuery<DamageableComponent>();
        _damageOverTimeQuery = GetEntityQuery<DamageOverTimeComponent>();
        _mobStateQuery = GetEntityQuery<MobStateComponent>();
        _victimInfectedQuery = GetEntityQuery<VictimInfectedComponent>();
        _xenoNestedQuery = GetEntityQuery<XenoNestedComponent>();

        SubscribeLocalEvent<DamageMobStateComponent, MapInitEvent>(OnDamageMobStateMapInit);

        SubscribeLocalEvent<DamageOverTimeComponent, StartCollideEvent>(OnDamageOverTimeStartCollide);

        SubscribeLocalEvent<UserDamageOverTimeComponent, EndCollideEvent>(OnDamageOverTimeEndCollide);

        SubscribeLocalEvent<DamageMultiplierFlagsComponent, DamageModifyEvent>(OnMultiplierFlagsDamageModify,
            after:
            [
                typeof(SharedArmorSystem), typeof(BlockingSystem), typeof(InventorySystem), typeof(SharedBorgSystem),
                typeof(SharedMarineOrdersSystem), typeof(CMArmorSystem), typeof(SharedXenoPheromonesSystem),
            ]);

        SubscribeLocalEvent<GunDamageMultipliersComponent, AmmoShotEvent>(OnGunDamageMultipliersAmmoShot);

        SubscribeLocalEvent<MaxDamageComponent, BeforeDamageChangedEvent>(OnMaxBeforeDamageChanged);
        SubscribeLocalEvent<MaxDamageComponent, DamageModifyEvent>(OnMaxDamageModify,
            after:
            [
                typeof(SharedArmorSystem), typeof(BlockingSystem), typeof(InventorySystem), typeof(SharedBorgSystem),
                typeof(SharedMarineOrdersSystem), typeof(CMArmorSystem), typeof(SharedXenoPheromonesSystem),
            ]);

        SubscribeLocalEvent<DamageDealtModifierComponent, GetMeleeDamageEvent>(OnDamageModifierGetMeleeDamage);

        SubscribeLocalEvent<DamageReceivedModifierComponent, DamageModifyEvent>(OnDamageReceivedDamageModify,
            after:
            [
                typeof(SharedArmorSystem), typeof(BlockingSystem), typeof(InventorySystem), typeof(SharedBorgSystem),
                typeof(SharedMarineOrdersSystem), typeof(CMArmorSystem), typeof(SharedXenoPheromonesSystem),
            ]);

        SubscribeLocalEvent<ProjectileDamageReceivedComponent, DamageModifyEvent>(OnProjectileDamageReceivedModify,
            after:
            [
                typeof(SharedArmorSystem), typeof(BlockingSystem), typeof(InventorySystem), typeof(SharedBorgSystem),
                typeof(SharedMarineOrdersSystem), typeof(CMArmorSystem), typeof(SharedXenoPheromonesSystem),
            ]);

        SubscribeLocalEvent<DamageOnPulledWhileCritComponent, MobStateChangedEvent>(OnDamageOnPulledMobState);

        SubscribeLocalEvent<ActiveDamageOnPulledWhileCritComponent, MoveEvent>(OnActiveDamageOnPulledMove);
        SubscribeLocalEvent<ActiveDamageOnPulledWhileCritComponent, MobStateChangedEvent>(OnActiveDamageOnPulledMobState);
        SubscribeLocalEvent<ActiveDamageOnPulledWhileCritComponent, XenoTargetDevouredAttemptEvent>(OnActiveDamageOnPulledDevoured);

        SubscribeLocalEvent<DamageReceivedModifierWhenUnanchoredComponent, DamageModifyEvent>(
            OnDamageReceivedModifierWhenUnanchoredModify,
            after:
            [
                typeof(SharedArmorSystem), typeof(BlockingSystem), typeof(InventorySystem), typeof(SharedBorgSystem),
                typeof(SharedMarineOrdersSystem), typeof(CMArmorSystem), typeof(SharedXenoPheromonesSystem),
            ]
        );

        _bruteTypes.Clear();
        _burnTypes.Clear();

        if (_prototypes.TryIndex(BruteGroup, out var bruteProto))
        {
            foreach (var type in bruteProto.DamageTypes)
            {
                _bruteTypes.Add(type);
            }
        }

        if (_prototypes.TryIndex(BurnGroup, out var burnProto))
        {
            foreach (var type in burnProto.DamageTypes)
            {
                _burnTypes.Add(type);
            }
        }
    }

    private void OnProjectileDamageReceivedModify(Entity<ProjectileDamageReceivedComponent> ent, ref DamageModifyEvent args)
    {
        if (HasComp<ProjectileComponent>(args.Tool))
            args.Damage *= ent.Comp.Multiplier;
    }

    private void OnDamageMobStateMapInit(Entity<DamageMobStateComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.DamageAt = _timing.CurTime + ent.Comp.Cooldown;
        DirtyField(ent, ent.Comp, nameof(ent.Comp.DamageAt));
    }

    private void OnDamageOverTimeStartCollide(Entity<DamageOverTimeComponent> ent, ref StartCollideEvent args)
    {
        if (_net.IsClient)
            return;

        var other = args.OtherEntity;
        if (CanDamage(ent, other))
            EnsureComp<UserDamageOverTimeComponent>(other);
    }

    private void OnDamageOverTimeEndCollide(Entity<UserDamageOverTimeComponent> ent, ref EndCollideEvent args)
    {
        if (_net.IsClient)
            return;

        foreach (var contact in _physics.GetContactingEntities(ent, approximate: true))
        {
            if (_damageOverTimeQuery.HasComp(contact))
                return;
        }

        RemCompDeferred<UserDamageOverTimeComponent>(ent);
    }

    private void OnMultiplierFlagsDamageModify(Entity<DamageMultiplierFlagsComponent> ent, ref DamageModifyEvent args)
    {
        if (!_damageableQuery.HasComp(ent) ||
            !TryComp(args.Tool, out DamageMultipliersComponent? multComponent))
        {
            return;
        }

        foreach (var flag in multComponent.Multipliers.Keys)
        {
            if ((ent.Comp.Flags & flag) == DamageMultiplierFlag.None)
                continue;

            args.Damage *= multComponent.Multipliers[flag];
        }
    }

    private void OnGunDamageMultipliersAmmoShot(Entity<GunDamageMultipliersComponent> ent, ref AmmoShotEvent args)
    {
        foreach (var projectile in args.FiredProjectiles)
        {
            var comp = EnsureComp<DamageMultipliersComponent>(projectile);
            comp.Multipliers = ent.Comp.Multipliers;
        }
    }

    private void OnMaxBeforeDamageChanged(Entity<MaxDamageComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Cancelled ||
            !_damageableQuery.TryComp(ent, out var damageable))
        {
            return;
        }

        if (damageable.TotalDamage >= ent.Comp.Max && args.Damage.GetTotal() > FixedPoint2.Zero)
            args.Cancelled = true;
    }

    private void OnMaxDamageModify(Entity<MaxDamageComponent> ent, ref DamageModifyEvent args)
    {
        if (!_damageableQuery.TryComp(ent, out var damageable))
            return;

        var modifyTotal = args.Damage.GetTotal();
        if (modifyTotal <= FixedPoint2.Zero || damageable.TotalDamage + modifyTotal <= ent.Comp.Max)
            return;

        var remaining = ent.Comp.Max - damageable.TotalDamage;
        if (ent.Comp.Max <= FixedPoint2.Zero)
        {
            args.Damage *= 0;
            return;
        }

        if (modifyTotal <= remaining)
            return;

        args.Damage *= remaining.Float() / modifyTotal.Float();
    }

    private void OnDamageModifierGetMeleeDamage(Entity<DamageDealtModifierComponent> ent, ref GetMeleeDamageEvent args)
    {
        args.Damage *= ent.Comp.MeleeMultiplier;
    }

    private void OnDamageReceivedDamageModify(Entity<DamageReceivedModifierComponent> ent, ref DamageModifyEvent args)
    {
        foreach (var (type, amount) in args.Damage.DamageDict)
        {
            if (amount <= FixedPoint2.Zero)
                continue;

            if (ent.Comp.Multiplier != 1)
                args.Damage.DamageDict[type] *= ent.Comp.Multiplier;
            if (ent.Comp.BruteMultiplier != 1 && _bruteTypes.Contains(type))
                args.Damage.DamageDict[type] *= ent.Comp.BruteMultiplier;
            else if (ent.Comp.BurnMultiplier != 1 && _burnTypes.Contains(type))
                args.Damage.DamageDict[type] *= ent.Comp.BurnMultiplier;
        }
    }

    private void OnDamageOnPulledMobState(Entity<DamageOnPulledWhileCritComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Critical)
            return;

        if (EnsureComp(ent, out ActiveDamageOnPulledWhileCritComponent active))
            return;

        active.Damage = ent.Comp.Damage;
        active.PullerWhitelist = ent.Comp.PullerWhitelist;
        active.Every = ent.Comp.Every;
        Dirty(ent, active);
    }

    private void OnActiveDamageOnPulledMove(Entity<ActiveDamageOnPulledWhileCritComponent> ent, ref MoveEvent args)
    {
        if (ent.Comp.Damage == null)
            return;

        if (!_rmcPulling.IsBeingPulled(ent.Owner, out var user) ||
            !_entityWhitelist.IsWhitelistPassOrNull(ent.Comp.PullerWhitelist, user))
        {
            if (ent.Comp.Pulled)
            {
                ent.Comp.Pulled = false;
                Dirty(ent);
            }

            return;
        }

        if (!args.NewPosition.TryDistance(EntityManager, _transform, args.OldPosition, out var distance))
            return;

        if (!ent.Comp.Pulled)
            ent.Comp.Pulled = true;

        ent.Comp.Accumulator += distance;
        Dirty(ent);
    }

    private void OnActiveDamageOnPulledMobState(Entity<ActiveDamageOnPulledWhileCritComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Critical)
            RemCompDeferred<ActiveDamageOnPulledWhileCritComponent>(ent);
    }

    private void OnActiveDamageOnPulledDevoured(Entity<ActiveDamageOnPulledWhileCritComponent> ent, ref XenoTargetDevouredAttemptEvent args)
    {
        DoLethalDamage(ent.Owner);
        args.Cancelled = true;
    }

    private void OnDamageReceivedModifierWhenUnanchoredModify(Entity<DamageReceivedModifierWhenUnanchoredComponent> ent, ref DamageModifyEvent args)
    {
        if (!TryComp(ent, out TransformComponent? xform) ||
            xform.Anchored)
        {
            return;
        }

        var total = args.Damage.GetTotal();
        if (total <= FixedPoint2.Zero)
            return;

        args.Damage *= ent.Comp.Multiplier;
    }

    /// <remarks>Do not use when <see cref="equal"/> already has damage types from <see cref="groupId"/></remarks>
    public DamageSpecifier DistributeDamageCached(Entity<DamageableComponent?> damageable, ProtoId<DamageGroupPrototype> groupId, FixedPoint2 amount, DamageSpecifier? equal = null)
    {
        equal ??= new DamageSpecifier();
        if (!_damageableQuery.Resolve(damageable, ref damageable.Comp, false))
            return equal;

        if (!_prototypes.TryIndex(groupId, out var group))
            return equal;

        _types.Clear();
        foreach (var type in group.DamageTypes)
        {
            if (damageable.Comp.Damage.DamageDict.TryGetValue(type, out var current) &&
                current > FixedPoint2.Zero)
            {
                _types.Add(type);
            }
        }

        var damage = equal.DamageDict;
        var add = amount > FixedPoint2.Zero;
        var left = amount;
        while (add ? left > 0 : left < 0)
        {
            var lastLeft = left;
            for (var i = _types.Count - 1; i >= 0; i--)
            {
                var type = _types[i];
                var current = damageable.Comp.Damage.DamageDict[type];

                var existingHeal = add ? -damage.GetValueOrDefault(type) : damage.GetValueOrDefault(type);
                left += existingHeal;
                var toDamage = add
                    ? FixedPoint2.Min(existingHeal + left / (i + 1), current)
                    : -FixedPoint2.Min(-(existingHeal + left / (i + 1)), current);
                if (current <= FixedPoint2.Abs(toDamage))
                    _types.RemoveAt(i);

                damage[type] = toDamage;
                left -= toDamage;
            }

            if (lastLeft == left)
                break;
        }

        return equal;
    }

    public DamageSpecifier DistributeHealing(Entity<DamageableComponent?> damageable, ProtoId<DamageGroupPrototype> groupId, FixedPoint2 amount)
    {
        if (amount > FixedPoint2.Zero)
            amount = -amount;

        return DistributeDamageCached(damageable, groupId, amount);
    }

    /// <remarks>Do not use when <see cref="equal"/> already has damage types from <see cref="groupId"/></remarks>
    public DamageSpecifier DistributeHealingCached(Entity<DamageableComponent?> damageable, ProtoId<DamageGroupPrototype> groupId, FixedPoint2 amount, DamageSpecifier? equal = null)
    {
        if (amount > FixedPoint2.Zero)
            amount = -amount;

        return DistributeDamageCached(damageable, groupId, amount, equal);
    }

    public DamageSpecifier DistributeTypes(Entity<DamageableComponent?> damageable, FixedPoint2 amount)
    {
        var equal = new DamageSpecifier();
        foreach (var group in _prototypes.EnumeratePrototypes<DamageGroupPrototype>())
        {
            equal = DistributeDamageCached(damageable, group.ID, amount, equal);
        }

        return equal;
    }

    public DamageSpecifier DistributeTypesTotal(Entity<DamageableComponent?> damageable, FixedPoint2 amount)
    {
        var equal = new DamageSpecifier();
        foreach (var group in _prototypes.EnumeratePrototypes<DamageGroupPrototype>())
        {
            var total = equal?.GetTotal() ?? FixedPoint2.Zero;
            var left = amount - total;
            if (left <= FixedPoint2.Zero)
            {
                break;
            }

            equal = DistributeDamageCached(damageable, group.ID, left, equal);
        }

        return equal ?? new DamageSpecifier();
    }

    protected virtual void DoEmote(EntityUid ent, ProtoId<EmotePrototype> emote)
    {
    }

    private bool CanDamage(Entity<DamageOverTimeComponent> damage, Entity<MobStateComponent?> target)
    {
        if (damage.Comp.BarricadeDamage != null && _barricadeQuery.HasComp(target))
            return true;

        if (!_entityWhitelist.IsWhitelistPassOrNull(damage.Comp.Whitelist, target))
            return false;

        if (!Resolve(target, ref target.Comp, false))
            return HasComp<VehicleComponent>(target);

        if (!damage.Comp.AffectsDead && _mobState.IsDead(target))
            return false;

        if (!damage.Comp.AffectsCrit && _mobState.IsCritical(target))
            return false;

        if (!damage.Comp.AffectsInfectedNested &&
            _xenoNestedQuery.HasComp(target) &&
            _victimInfectedQuery.HasComp(target))
        {
            return false;
        }

        return true;
    }

    private void DoDamage(Entity<DamageOverTimeComponent> damageEnt, EntityUid target, DamageSpecifier damage, bool ignoreResistances = false, bool acidic = false)
    {
        var damageBase = damage;

        if (acidic)
            damageBase = _xeno.TryApplyXenoAcidDamageMultiplier(target, damageBase);

        if (damageEnt.Comp.Multipliers is { } multipliers)
        {
            foreach (var multiplier in multipliers)
            {
                if (_entityWhitelist.IsWhitelistPass(multiplier.Whitelist, target))
                {
                    _damageable.TryChangeDamage(target, damageBase * multiplier.Multiplier, ignoreResistances);
                    return;
                }
            }
        }

        _damageable.TryChangeDamage(target, damageBase, ignoreResistances);
    }

    public virtual bool TryGetDestroyedAt(EntityUid destructible, [NotNullWhen(true)] out FixedPoint2? destroyed)
    {
        // TODO RMC14
        destroyed = default;
        return false;
    }

    public bool HasAnyDamage(Entity<DamageableComponent?> damageable, DamageSpecifier damage)
    {
        if (!_damageableQuery.Resolve(damageable, ref damageable.Comp, false))
            return false;

        foreach (var (type, _) in damage.DamageDict)
        {
            if (damageable.Comp.Damage.DamageDict.TryGetValue(type, out var healValue) &&
                healValue > FixedPoint2.Zero)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///   Does a lethal amount of asphyxiation damage to the given mob. Optionally checks for critical state.
    /// </summary>
    public void DoLethalDamage(EntityUid target, bool checkCrit = true, EntityUid? origin = null)
    {
        if (!_mobState.IsCritical(target) && checkCrit)
            return;

        if (_mobThresholds.TryGetDeadThreshold(target, out var mobThreshold)
            && TryComp<DamageableComponent>(target, out var damageable))
        {
            var lethalAmountOfDamage = mobThreshold.Value - damageable.TotalDamage;
            var type = _prototypes.Index(LethalDamageType);
            var lethalDamage = new DamageSpecifier(type, lethalAmountOfDamage);
            _damageable.TryChangeDamage(target, lethalDamage, true, origin: origin);
        }
    }

    /// <summary>
    /// This copies any damage values in other than are higher than mergeTarget into mergeTarget.
    /// Supports scaling the other damage first (more efficient than allocating a new DamageSpecifier)
    /// </summary>
    public void MergeHigherSpecifiers(DamageSpecifier mergeTarget, DamageSpecifier? other, float otherScaleFactor = 1.0f)
    {
        if (other == null)
            return;

        var damageDict = mergeTarget.DamageDict;
        foreach (var (type, value) in other.DamageDict)
        {
            var otherDamage = value * otherScaleFactor;
            if (damageDict.TryGetValue(type, out var existing))
            {
                damageDict[type] = FixedPoint2.Max(existing, otherDamage);
            }
            else
            {
                damageDict[type] = otherDamage;
            }
        }
    }

    public bool TryScaleDamageOverTimeDamage(Entity<DamageOverTimeComponent?> ent, float scale)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return false;

        if (ent.Comp.Damage == null)
            return true; // treat this as scaling 0 damage, which is valid.

        if (1f - float.Epsilon * 100f < scale && scale < 1f + float.Epsilon * 100f)
            return true; // scaling by 1, effectively. Don't do anything and consider it done.

        ent.Comp.Damage *= scale;

        DirtyField(ent, ent.Comp, nameof(ent.Comp.Damage));

        return true;
    }

    private bool CanTakeNonDeadDamage(EntityUid uid)
    {
        var ev = new DamageStateNonDeadAttemptEvent();
        RaiseLocalEvent(uid, ref ev);
        return !ev.Cancelled;
    }

    public override void Update(float frameTime)
    {
        var time = _timing.CurTime;
        var damageMobStateQuery = EntityQueryEnumerator<DamageMobStateComponent>();
        while (damageMobStateQuery.MoveNext(out var uid, out var comp))
        {
            if (time < comp.DamageAt)
                continue;

            comp.DamageAt = time + comp.Cooldown;
            DirtyField(uid, comp, nameof(comp.DamageAt));

            if (!_mobStateQuery.TryComp(uid, out var state) ||
                !_damageableQuery.TryComp(uid, out var damageable))
            {
                continue;
            }

            switch (state.CurrentState)
            {
                case MobState.Alive:
                    if (!HasAnyDamage((uid, damageable), comp.NonDeadDamage) || !CanTakeNonDeadDamage(uid))
                        break;

                    _damageable.TryChangeDamage(uid, comp.NonDeadDamage, true, damageable: damageable);
                    break;
                case MobState.Critical:
                    if (CanTakeNonDeadDamage(uid))
                        _damageable.TryChangeDamage(uid, comp.NonDeadDamage, true, damageable: damageable);

                    var ev = new DamageStateCritBeforeDamageEvent(comp.CritDamage);
                    RaiseLocalEvent(uid, ref ev);
                    _damageable.TryChangeDamage(uid, ev.Damage, true, damageable: damageable);
                    break;
            }
        }

        var pulledQuery = EntityQueryEnumerator<ActiveDamageOnPulledWhileCritComponent>();
        while (pulledQuery.MoveNext(out var uid, out var comp))
        {
            if (comp.Accumulator >= comp.Every)
            {
                var (div, rem) = (comp.Accumulator / comp.Every, comp.Accumulator % comp.Every);
                if (comp.Damage != null)
                    _damageable.TryChangeDamage(uid, comp.Damage * div);

                comp.Accumulator = rem;
            }
        }

        // if this ever runs on the client then Dirty() needs to be added back when
        // the NextDamageAt fields are modified
        if (_net.IsClient)
            return;

        var damageOverTimeQuery = EntityQueryEnumerator<DamageOverTimeComponent>();
        while (damageOverTimeQuery.MoveNext(out var uid, out var damage))
        {
            if (time >= damage.NextDamageAt)
            {
                damage.NextDamageAt = time + damage.DamageEvery;

                var anchoredEnumerator = _rmcMap.GetAnchoredEntitiesEnumerator(uid);
                while (anchoredEnumerator.MoveNext(out var anchored))
                {
                    if (!_barricadeQuery.HasComp(anchored))
                        continue;

                    if (damage.BarricadeDamage == null)
                        continue;

                    var userDamage = EnsureComp<UserDamageOverTimeComponent>(anchored);
                    if (time < userDamage.NextDamageAt)
                        continue;

                    userDamage.NextDamageAt = time;
                    DoDamage((uid, damage), anchored, damage.BarricadeDamage);

                    // EXTREMELY FAITHFUL REMAKE
                    // (i don't want to track this properly right now please god get me out of spitter/boiler code)
                    if (_random.Prob(0.75f))
                        _audio.PlayPvs(damage.BarricadeSound, anchored);
                }
            }

            if (damage.InitDamaged)
                continue;

            damage.InitDamaged = true;
            foreach (var contact in _physics.GetEntitiesIntersectingBody(uid, (int) damage.Collision))
            {
                if (CanDamage((uid, damage), contact))
                    EnsureComp<UserDamageOverTimeComponent>(contact);
            }
        }

        var userDamageOverTimeQuery = EntityQueryEnumerator<UserDamageOverTimeComponent>();
        while (userDamageOverTimeQuery.MoveNext(out var user, out var userDamage))
        {
            if (time < userDamage.NextDamageAt)
                continue;

            var contacts = _physics.GetEntitiesIntersectingBody(user, (int) userDamage.Collision);
            if (contacts.Count == 0)
            {
                RemCompDeferred<UserDamageOverTimeComponent>(user);
                continue;
            }

            var damagingContacts = 0;
            var highestRadiation = 0f;
            EntityUid? radiationSource = null;
            _mergedDamage.DamageDict.Clear();
            _mergedArmorPiercingDamage.DamageDict.Clear();
            _mergedEmotes.Clear();
            _mergedPopups.Clear();
            _collectedSounds.Clear();

            // We go over every contact and keep the highest damage for EVERY category.
            // That is, if one contact does 5 brute and 10 heat, and another does 10 brute and 5 heat,
            // we take 10 brute and 10 heat.
            foreach (var contact in contacts)
            {
                if (!_damageOverTimeQuery.TryComp(contact, out var damage))
                    continue;

                if (damage.Cover != null)
                {
                    var userCoordinates = Transform(user).Coordinates;
                    var covered = false;

                    if (_transform.GetGrid(userCoordinates) is { } gridUid &&
                        TryComp<MapGridComponent>(gridUid, out var grid))
                    {
                        var tileIndices = _mapSystem.TileIndicesFor(gridUid, grid, userCoordinates);
                        var anchoredEntities = _mapSystem.GetAnchoredEntities(gridUid, grid, tileIndices);

                        foreach (var anchored in anchoredEntities)
                        {
                            if (_entityWhitelist.IsWhitelistPass(damage.Cover, anchored))
                            {
                                covered = true;
                                break;
                            }
                        }

                        if (!covered)
                        {
                            // Also check the damaging entity itself being covered, not just the user's tile
                            var allDamagingCovered = _rmcMap.GetAnchoredEntitiesEnumerator(contact);
                            while (allDamagingCovered.MoveNext(out var damagingCovered))
                            {
                                if (_entityWhitelist.IsWhitelistPass(damage.Cover, damagingCovered))
                                {
                                    covered = true;
                                    break;
                                }
                            }
                        }
                    }

                    if (covered)
                        continue;
                }

                if (!damage.AffectsDead && _mobState.IsDead(user))
                    continue;

                if (!damage.AffectsCrit && _mobState.IsCritical(user))
                    continue;

                if (!damage.AffectsInfectedNested &&
                    _xenoNestedQuery.HasComp(user) &&
                    _victimInfectedQuery.HasComp(user))
                {
                    continue;
                }

                if (!_entityWhitelist.IsWhitelistPassOrNull(damage.Whitelist, user))
                    continue;

                if (_hive.FromSameHive(contact, user))
                    continue;

                damagingContacts += 1;

                var scale = 1.0f;

                if (damage.Acidic && HasComp<XenoComponent>(user))
                    scale *= XenoSystem.XENO_ACID_DAMAGE_MULT;

                if (damage.Multipliers is { } multipliers)
                {
                    foreach (var multiplier in multipliers)
                    {
                        if (_entityWhitelist.IsWhitelistPass(multiplier.Whitelist, user))
                        {
                            scale *= (float)multiplier.Multiplier;
                        }
                    }
                }

                MergeHigherSpecifiers(_mergedDamage, damage.Damage, scale);
                MergeHigherSpecifiers(_mergedArmorPiercingDamage, damage.ArmorPiercingDamage, scale);

                if (damage.RadiationPerSecond is { } radiationPerSecond &&
                    radiationPerSecond > highestRadiation &&
                    _entityWhitelist.IsWhitelistPassOrNull(damage.RadiationWhitelist, user))
                {
                    highestRadiation = radiationPerSecond;
                    radiationSource = contact;
                }

                if (damage.Emotes is { Count: > 0 } emotes)
                {
                    _mergedEmotes.UnionWith(emotes);
                }

                if (damage.Popup is { } popup &&
                    !_entityWhitelist.IsWhitelistPass(damage.PopupBlacklist, user))
                {
                    _mergedPopups.Add(popup);
                }

                if (damage.Sound is { } sound)
                {
                    _collectedSounds.Add(sound);
                }

                // Try to prevent/mitigate performance degredation from unexpectedly high counts of damaging contacts.
                if (damagingContacts >= 20)
                    break;
            }

            if (damagingContacts > 0)
            {
                userDamage.NextDamageAt = time + userDamage.DamageEvery;

                if (_mergedDamage.AnyPositive())
                    _damageable.TryChangeDamage(user, _mergedDamage);

                if (_mergedArmorPiercingDamage.AnyPositive())
                    _damageable.TryChangeDamage(user, _mergedArmorPiercingDamage, true);

                if (radiationSource is { } source)
                    RaiseLocalEvent(user, new OnIrradiatedEvent((float)userDamage.DamageEvery.TotalSeconds, highestRadiation, source));

                if (_mergedEmotes.Count > 0)
                {
                    var emote = _random.Pick(_mergedEmotes);
                    DoEmote(user, emote);
                }

                if (_mergedPopups.Count > 0 && _random.Prob(0.5f))
                {
                    var popup = _random.Pick(_mergedPopups);
                    _popup.PopupEntity(popup, user, user, PopupType.SmallCaution);
                }

                if (_collectedSounds.Count > 0)
                {
                    var sound = _random.Pick(_collectedSounds);
                    _audio.PlayPvs(sound, user);
                }
            }
        }

        var rmcapplyonthesholdquery = EntityQueryEnumerator<RMCApplyOnDamageThresholdComponent, DamageableComponent>();
        while (rmcapplyonthesholdquery.MoveNext(out var uid, out var apply, out var damagable))
        {
            if (time < apply.NextCheck)
                continue;

            apply.NextCheck = time + apply.CheckEvery;

            foreach (var thres in apply.Thresholds)
            {
                if (!damagable.DamagePerGroup.TryGetValue(thres.DamageType, out var damage))
                    continue;

                if (damage < thres.Threshold)
                    continue;

                _status.TryAddStatusEffect(uid, thres.StatusName, thres.Duration, true, thres.StatusComponent);
            }
        }
    }
}
