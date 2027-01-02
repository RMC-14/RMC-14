using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared._RMC14.Damage;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.NightVision;
using Content.Shared._RMC14.Sprite;
using Content.Shared._RMC14.Xenonids.Announce;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.CCVar;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Prototypes;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using Robust.Shared.Configuration;

namespace Content.Shared._RMC14.Xenonids.Hive;

public abstract partial class SharedXenoHiveSystem : EntitySystem
{
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private SharedBroadphaseSystem _broadphase = default!;
    [Dependency] private IComponentFactory _compFactory = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private RMCTemporaryInvincibilitySystem _invincibility = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedNightVisionSystem _nightVision = default!;
    [Dependency] private NpcFactionSystem _npcFaction = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedRMCSpriteSystem _rmcSprite = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private XenoSystem _xeno = default!;
    [Dependency] private SharedXenoAnnounceSystem _xenoAnnounce = default!;

    private EntityQuery<HiveComponent> _query;
    private EntityQuery<HiveMemberComponent> _memberQuery;

    private readonly HashSet<EntityUid> _contacting = new();

    private TimeSpan _burrowedLarvaHiveCoreInvincibilityTimeSeconds;
    private TimeSpan _burrowedLarvaQueenInvincibilityTime;
    private TimeSpan _burrowedLarvaFallbackInvincibilityTime;

    public override void Initialize()
    {
        _query = GetEntityQuery<HiveComponent>();
        _memberQuery = GetEntityQuery<HiveMemberComponent>();

        SubscribeLocalEvent<DropshipHijackStartEvent>(OnDropshipHijackStart);

        SubscribeLocalEvent<MarineComponent, StunnedEvent>(OnStunned);
        SubscribeLocalEvent<MarineComponent, KnockedDownEvent>(OnStunned);

        SubscribeLocalEvent<HiveComponent, MapInitEvent>(OnMapInit);

        SubscribeLocalEvent<XenoEvolutionGranterComponent, MobStateChangedEvent>(OnGranterMobStateChanged);
        SubscribeLocalEvent<XenoEvolutionGranterComponent, EntityTerminatingEvent>(OnGranterTerminating);

        SubscribeLocalEvent<AutoAssignHiveComponent, ComponentStartup>(OnAutoAssignHiveAdded);

        SubscribeLocalEvent<HiveGunComponent, AmmoShotEvent>(OnHiveGunShot);

        SubscribeLocalEvent<XenoStunnedPreventCollisionComponent, PreventCollideEvent>(OnStunnedPreventCollide);

        SubscribeLocalEvent<HiveColoredComponent, HiveChangedEvent>(OnHiveColoredHiveChanged);

        Subs.CVar(_config, RMCCVars.BurrowedLarvaHiveCoreInvincibilityTimeSeconds, v => _burrowedLarvaHiveCoreInvincibilityTimeSeconds = TimeSpan.FromSeconds(v), true);
        Subs.CVar(_config, RMCCVars.BurrowedLarvaQueenInvincibilityTimeSeconds, v => _burrowedLarvaQueenInvincibilityTime = TimeSpan.FromSeconds(v), true);
        Subs.CVar(_config, RMCCVars.BurrowedLarvaFallbackInvincibilityTimeSeconds, v => _burrowedLarvaFallbackInvincibilityTime = TimeSpan.FromSeconds(v), true);
    }

    private void OnHiveColoredHiveChanged(Entity<HiveColoredComponent> ent, ref HiveChangedEvent args)
    {
        var color = args.Hive is { } hive ? hive.Comp.Color : Color.White;
        _rmcSprite.SetColor(ent.Owner, color);
    }

    private void OnDropshipHijackStart(ref DropshipHijackStartEvent ev)
    {
        var hives = EntityQueryEnumerator<HiveComponent>();
        while (hives.MoveNext(out var uid, out var hive))
        {
            if (hive.HijackSurged)
                continue;

            hive.HijackSurged = true;
            Dirty(uid, hive);

            var boost = Spawn(null, MapCoordinates.Nullspace);
            var evoOverride = EnsureComp<EvolutionOverrideComponent>(boost);
            evoOverride.Amount = 10;
            Dirty(boost, evoOverride);

            EnsureComp<TimedDespawnComponent>(boost).Lifetime = 180;
            break;
        }
    }

    private void OnStunned<T>(Entity<MarineComponent> marine, ref T ev)
    {
        _contacting.Clear();
        _physics.GetContactingEntities(marine.Owner, _contacting);

        foreach (var contacting in _contacting)
        {
            if (!HasComp<XenoStunnedPreventCollisionComponent>(contacting))
                continue;

            _broadphase.RegenerateContacts(marine.Owner);
            break;
        }
    }

    private void OnGranterMobStateChanged(Entity<XenoEvolutionGranterComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        ClearHiveQueen(ent.Owner, died: true);
    }

    private void OnGranterTerminating(Entity<XenoEvolutionGranterComponent> ent, ref EntityTerminatingEvent args)
    {
        if (_mobState.IsDead(ent))
            return;

        ClearHiveQueen(ent.Owner);
    }

    private void OnMapInit(Entity<HiveComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.AnnouncedUnlocks.Clear();
        ent.Comp.Unlocks.Clear();
        ent.Comp.AnnouncementsLeft.Clear();

        foreach (var prototype in _prototypes.EnumeratePrototypes<EntityPrototype>())
        {
            if (!prototype.TryComp(out XenoComponent? xeno, _compFactory))
                continue;

            if (xeno.UnlockAt == TimeSpan.Zero || prototype.HasComponent<XenoHiddenComponent>(_compFactory))
                continue;

            ent.Comp.Unlocks.GetOrNew(xeno.UnlockAt).Add(prototype.ID);

            if (!ent.Comp.AnnouncementsLeft.Contains(xeno.UnlockAt))
                ent.Comp.AnnouncementsLeft.Add(xeno.UnlockAt);
        }

        foreach (var unlock in ent.Comp.Unlocks)
        {
            unlock.Value.Sort();
        }

        ent.Comp.AnnouncementsLeft.Sort();
    }

    /// <summary>
    /// Tries to get the hive from a member, returning null if it has no hive or it is invalid.
    /// </summary>
    public Entity<HiveComponent>? GetHive(Entity<HiveMemberComponent?> member)
    {
        if (!_memberQuery.Resolve(member, ref member.Comp, false))
            return null;

        if (member.Comp.Hive is not { } uid || TerminatingOrDeleted(uid))
            return null;

        if (!_query.TryComp(uid, out var comp))
            return null;

        return (uid, comp);
    }

    /// <summary>
    /// Gets the hive component either of the hive entity itself, or the hive of a hive member.
    /// </summary>
    /// <param name="uid">uid of the hive itself, or a member of a hive.</param>
    public Entity<HiveComponent>? GetHiveOrSelf(EntityUid uid)
    {
        if (_query.TryComp(uid, out var comp))
        {
            return TerminatingOrDeleted(uid) ? null : (uid, comp);
        }
        else
        {
            return GetHive(uid);
        }
    }

    public Entity<HiveComponent>? GetHiveByName(string hiveName)
    {
        var query = EntityQueryEnumerator<HiveComponent>();

        while (query.MoveNext(out var uid, out var hive))
        {
            if (MetaData(uid).EntityName == hiveName)
                return (uid, hive);
        }

        return null;
    }

    public bool TryGetHiveBySlot(int position, out EntityUid hive)
    {
        var query = EntityQueryEnumerator<HiveSlotComponent>();
        while (query.MoveNext(out var uid, out var slot))
        {
            if (slot.Position == position)
            {
                hive = uid;
                return true;
            }
        }

        hive = default;
        return false;
    }

    /// <summary>
    /// Returns true if the entity has a valid hive, i.e. it isn't a rogue xeno.
    /// Only use this if you don't need to use the hive for anything after.
    /// </summary>
    public bool HasHive(Entity<HiveMemberComponent?> member)
    {
        return GetHive(member) != null;
    }

    /// <summary>
    /// Sets the hive for a member, if it's different.
    /// If it does not have HiveMemberComponent this method adds it.
    /// If the new HiveMember is a queen, it is now the new hiveQueen
    /// </summary>
    public void SetHive(Entity<HiveMemberComponent?> member, EntityUid? hive)
    {
        var comp = member.Comp ?? EnsureComp<HiveMemberComponent>(member);

        var old = comp.Hive;
        if (old == hive)
            return;

        Entity<HiveComponent>? hiveEnt = null;
        if (_query.TryComp(hive, out var hiveComp))
            hiveEnt = (hive.Value, hiveComp);
        else if (hive != null)
        {
            Log.Error($"Tried to set hive of {ToPrettyString(member)} to bad hive entity {ToPrettyString(hive)}");
            return; // invalid hive was passed, prevent it breaking anything else
        }

        comp.Hive = hive;
        Dirty(member, comp);

        if (HasComp<XenoEvolutionGranterComponent>(member) &&
            old is { } oldHiveUid &&
            _query.TryComp(oldHiveUid, out var oldHiveComp) &&
            oldHiveComp.CurrentQueen == member.Owner)
        {
            ClearHiveQueen((oldHiveUid, oldHiveComp));
        }

        if (HasComp<XenoEvolutionGranterComponent>(member) && hiveEnt.HasValue)
            SetHiveQueen(member, hiveEnt.Value);

        var ev = new HiveChangedEvent(hiveEnt, old);
        RaiseLocalEvent(member, ref ev);
    }

    public void SetColor(Entity<HiveComponent> hive, Color color)
    {
        hive.Comp.Color = color;
        Dirty(hive);
    }

    public Color GetColor(Entity<HiveComponent> hive)
    {
        return hive.Comp.Color;
    }

    public Color GetMemberColor(Entity<HiveMemberComponent?> member)
    {
        return GetHive(member) is { } hive ? hive.Comp.Color : Color.White;
    }

    /// <summary>
    /// Sets the hive of the destination entity to that of the source entity, if it has one.
    /// If the source has no hive this is a no-op.
    /// If dest does not have HiveMemberComponent this method adds it like with <see cref="SetHive"/>.
    /// </summary>
    public void SetSameHive(Entity<HiveMemberComponent?> src, Entity<HiveMemberComponent?> dest)
    {
        if (GetHive(src) is { } hive)
            SetHive(dest, hive);
    }

    /// <summary>
    /// Returns true if the entities have the same hive and it isn't null.
    /// Rogue xenos don't have the same hive as they aren't in one!
    /// </summary>
    public bool FromSameHive(Entity<HiveMemberComponent?> a, Entity<HiveMemberComponent?> b)
    {
        if (GetHive(a) is not { } aHive)
            return false;

        return IsMember(b, aHive);
    }

    /// <summary>
    /// Returns true if the entity is a member of a specific hive.
    /// If the hive is null this always returns false, you cannot use this to check for rogue xenos.
    /// </summary>
    public bool IsMember(Entity<HiveMemberComponent?> member, EntityUid? hive)
    {
        if (hive == null || GetHive(member) is not { } memberHive)
            return false;

        return memberHive.Owner == hive;
    }

    public bool HasHiveQueen(Entity<HiveComponent> hive)
    {
        return (hive.Comp.CurrentQueen is not null);
    }

    public bool HasAnyMembers(EntityUid hive)
    {
        var members = EntityQueryEnumerator<HiveMemberComponent>();
        while (members.MoveNext(out _, out var member))
        {
            if (member.Hive == hive)
                return true;
        }

        return false;
    }

    public bool SetHiveQueen(EntityUid queen, Entity<HiveComponent> hive)
    {
        if (hive.Comp.CurrentQueen == queen)
            return true;

        hive.Comp.CurrentQueen = queen;
        Dirty(hive);

        var ev = new XenoHiveQueenChangedEvent();
        RaiseLocalEvent(hive.Owner, ref ev);
        return true;
    }

    private void ClearHiveQueen(EntityUid queen, bool died = false)
    {
        if (GetHive(queen) is not { } hive || hive.Comp.CurrentQueen != queen)
            return;

        ClearHiveQueen(hive, died);
    }

    private void ClearHiveQueen(Entity<HiveComponent> hive, bool died = false)
    {
        hive.Comp.CurrentQueen = null;

        if (died)
        {
            hive.Comp.LastQueenDeath = _timing.CurTime;
            hive.Comp.AnnouncedQueenDeathCooldownOver = false;
            hive.Comp.AnnouncedNoQueenCooldownOver = false;
            hive.Comp.NewQueenAt = _timing.CurTime + hive.Comp.NewQueenCooldown;

            if (!hive.Comp.AllowNoQueenActions &&
                (hive.Comp.AlliedFactions.Count > 0 || hive.Comp.AlliedHives.Count > 0))
            {
                var factions = hive.Comp.AlliedFactions.ToList();
                var hives = hive.Comp.AlliedHives.ToList();

                foreach (var faction in factions)
                {
                    SetFactionAlly(hive, faction, false);
                }

                foreach (var otherHive in hives)
                {
                    SetHiveAlly(hive, otherHive, false);
                }

                _xenoAnnounce.AnnounceToHive(EntityUid.Invalid, hive.Owner, "With the death of the Queen, all alliances have been broken.");
            }
        }

        Dirty(hive);

        var ev = new XenoHiveQueenChangedEvent();
        RaiseLocalEvent(hive.Owner, ref ev);
    }

    public bool HasHiveCore(Entity<HiveComponent> hive)
    {
        return GetHiveCore(hive) is not null;
    }

    public bool TryGetHiveCore(EntityUid xeno, [NotNullWhen(true)] out EntityUid? core)
    {
        if (GetHive(xeno) is not { } hive || GetHiveCore(hive) is not { } coreEnt)
        {
            core = null;
            return false;
        }

        core = coreEnt;
        return true;
    }

    public EntityUid? GetHiveCore(Entity<HiveComponent> hive)
    {
        var hiveCoreQuerry = EntityQueryEnumerator<HiveCoreComponent>();
        while (hiveCoreQuerry.MoveNext(out var hiveCoreEnt, out _))
        {
            if (GetHive(hiveCoreEnt) == hive)
            {
                return hiveCoreEnt;
            }
        }

        return null;
    }

    public void ResetHiveCoreCooldown(Entity<HiveComponent> hive)
    {
        hive.Comp.NewCoreAt = _timing.CurTime;
        Dirty(hive);
    }

    public bool TryGetStructureLimit(Entity<HiveComponent> hive, EntProtoId structureProtoId, out int limit)
    {
        return hive.Comp.HiveStructureSlots.TryGetValue(structureProtoId, out limit);
    }

    public void RecordGib(Entity<HiveComponent> hive, GibbedXenoInfo info)
    {
        hive.Comp.GibbedXenos.Add(info);
        Dirty(hive);
    }

    public void SetSeeThroughContainers(Entity<HiveComponent?> hive, bool see)
    {
        if (!_query.Resolve(hive, ref hive.Comp, false))
            return;

        hive.Comp.SeeThroughContainers = see;
        var xenos = EntityQueryEnumerator<XenoComponent, HiveMemberComponent, NightVisionComponent>();
        while (xenos.MoveNext(out var uid, out _, out var member, out var nv))
        {
            if (member.Hive != hive)
                continue;

            _nightVision.SetSeeThroughContainers((uid, nv), see);
        }
    }

    public void AnnounceNeedsOvipositorToSameHive(Entity<HiveMemberComponent?> xeno)
    {
        if (GetHive(xeno) is not { } hive || hive.Comp.GotOvipositorPopup)
            return;

        hive.Comp.GotOvipositorPopup = true;
        Dirty(hive);

        // TODO: loc
        var msg = "Enough time has passed, we require the Queen in oviposition for evolution.";
        var xenos = EntityQueryEnumerator<XenoComponent, HiveMemberComponent, ActorComponent>();
        while (xenos.MoveNext(out var uid, out _, out var member, out _))
        {
            if (uid == xeno.Owner || member.Hive != hive)
                continue;

            _popup.PopupEntity(msg, uid, uid, PopupType.LargeCaution);
        }

        _xenoAnnounce.AnnounceToHive(default, hive, msg);
    }

    public bool TryGetTierLimit(Entity<HiveComponent?> hive, int tier, out FixedPoint2 value)
    {
        value = default;
        if (!_query.Resolve(hive, ref hive.Comp, false))
            return false;

        return hive.Comp.TierLimits.TryGetValue(tier, out value);
    }

    public bool TryGetFreeSlots(Entity<HiveComponent?> hive, EntProtoId caste, out int value)
    {
        value = default;
        if (!_query.Resolve(hive, ref hive.Comp, false))
            return false;

        return hive.Comp.FreeSlots.TryGetValue(caste, out value);
    }

    public void ChangeBurrowedLarva(int amount)
    {
        var hives = EntityQueryEnumerator<HiveComponent>();
        while (hives.MoveNext(out var uid, out var hive))
        {
            ChangeBurrowedLarva((uid, hive), amount);
        }
    }

    public void ChangeBurrowedLarva(Entity<HiveComponent> hive, int amount)
    {
        SetHiveBurrowedLarva(hive, hive.Comp.BurrowedLarva + amount);
    }

    private void SetHiveBurrowedLarva(Entity<HiveComponent> hive, int larva)
    {
        var initialValue = hive.Comp.BurrowedLarva;
        hive.Comp.BurrowedLarva = larva;
        Dirty(hive);

        if (larva >= initialValue)
            RaiseLocalEvent(new BurrowedLarvaAddedEvent(GetNetEntity(hive), larva));

        var ev = new BurrowedLarvaChangedEvent(larva);
        RaiseLocalEvent(hive, ref ev, true);
    }

    public void ChangeBurrowedLarvaDebt(int amount)
    {
        var hives = EntityQueryEnumerator<HiveComponent>();
        while (hives.MoveNext(out var uid, out var hive))
        {
            ChangeBurrowedLarvaDebt((uid, hive), amount);
        }
    }

    public void ChangeBurrowedLarvaDebt(Entity<HiveComponent> hive, int amount)
    {
        SetHiveBurrowedLarvaDebt(hive, hive.Comp.BurrowedLarvaDebt + amount);
    }

    private void SetHiveBurrowedLarvaDebt(Entity<HiveComponent> hive, int larvaDebt)
    {
        hive.Comp.BurrowedLarvaDebt = Math.Max(0, larvaDebt);
        Dirty(hive);
    }

    public bool JoinBurrowedLarva(Entity<HiveComponent> hive, ICommonSession session)
    {
        if (_net.IsClient)
            return false;

        if (hive.Comp.BurrowedLarva <= 0)
            return false;

        EntityUid? larva = null;

        bool TrySpawnAt<T>() where T : Component
        {
            var candidates = EntityQueryEnumerator<T, HiveMemberComponent>();
            while (candidates.MoveNext(out var uid, out _, out var member))
            {
                if (member.Hive != hive)
                    continue;

                if (_mobState.IsDead(uid))
                    continue;

                var position = _transform.GetMoverCoordinates(uid);
                larva = SpawnAttachedTo(hive.Comp.BurrowedLarvaId, position);
                _transform.AttachToGridOrMap(larva.Value);
                return true;
            }

            return false;
        }

        // Spawning grants temporary invincibility, the same mechanic a freshly burst larva gets.
        // The duration depends on where the larva spawns, in priority order: hive core, then the queen, then a fallback hive member.
        TimeSpan invincibilityTime;
        if (TrySpawnAt<HiveCoreComponent>())
            invincibilityTime = _burrowedLarvaHiveCoreInvincibilityTimeSeconds;
        else if (TrySpawnAt<XenoEvolutionGranterComponent>())
            invincibilityTime = _burrowedLarvaQueenInvincibilityTime;
        else if (TrySpawnAt<XenoComponent>())
            invincibilityTime = _burrowedLarvaFallbackInvincibilityTime;
        else
            return false;

        if (larva == null)
            return false;

        ChangeBurrowedLarva(hive, -1);

        _xeno.MakeXeno(larva.Value);
        SetHive(larva.Value, hive);

        _invincibility.GiveInvincibility(larva.Value, invincibilityTime);

        var newMind = _mind.CreateMind(session.UserId,
            Comp<MetaDataComponent>(larva.Value).EntityName);
        _mind.TransferTo(newMind, larva, ghostCheckOverride: true);
        _adminLog.Add(LogType.RMCBurrowedLarva,
            $"{session.Name:player} took a burrowed larva from hive {ToPrettyString(hive):hive}.");

        return true;
    }

    protected virtual void OnAutoAssignHiveAdded(Entity<AutoAssignHiveComponent> ent, ref ComponentStartup args)
    {
        EntityUid? hive = null;
        if (ent.Comp.HiveName is { } hiveName)
            hive = GetHiveByName(hiveName)?.Owner;
        else if (TryGetHiveBySlot(ent.Comp.Hive, out var slotHive))
            hive = slotHive;

        if (hive == null)
        {
            if (!ent.Comp.CreateIfMissing)
                Log.Debug($"Tried to auto assign hive to {ent.Comp.HiveName ?? $"slot {ent.Comp.Hive}"}, but no such hive was found");
            return;
        }

        SetHive(ent.Owner, hive);
    }

    private void OnHiveGunShot(Entity<HiveGunComponent> ent, ref AmmoShotEvent args)
    {
        foreach (var bullet in args.FiredProjectiles)
        {
            SetSameHive(ent.Owner, bullet);
        }
    }

    private void OnStunnedPreventCollide(Entity<XenoStunnedPreventCollisionComponent> ent, ref PreventCollideEvent args)
    {
        if (args.Cancelled)
            return;

        if (!HasComp<StunnedComponent>(args.OtherEntity) &&
            !HasComp<KnockedDownComponent>(args.OtherEntity))
        {
            return;
        }

        // This will make it so explosions and warrior punches do not throw someone through the door, for example
        if (_pulling.GetPuller(args.OtherEntity) is not { } puller ||
            !HasComp<XenoComponent>(puller))
        {
            return;
        }

        args.Cancelled = true;
    }


    public bool FromSameHiveOrAlly(Entity<HiveMemberComponent?> a, EntityUid b)
    {
        if (FromSameHive(a, b))
            return true;

        if (GetHive(a) is not { } aHive)
            return false;

        if (GetHive(b) is { } bHive)
            return aHive.Comp.AlliedHives.Contains(bHive.Owner);

        return _npcFaction.IsMemberOfAny(b, aHive.Comp.AlliedFactions);
    }

    public bool IsMemberOrAlly(Entity<HiveMemberComponent?> member, EntityUid? hive)
    {
        if (hive == null)
            return false;

        if (IsMember(member, hive))
            return true;

        if (!_query.TryComp(hive, out var hiveComp))
            return false;

        if (GetHive(member) is { } memberHive)
            return hiveComp.AlliedHives.Contains(memberHive.Owner);

        return _npcFaction.IsMemberOfAny(member.Owner, hiveComp.AlliedFactions);
    }

    public bool IsFactionAllyBanned(Entity<HiveComponent> hive, ProtoId<NpcFactionPrototype> faction)
    {
        return hive.Comp.BannedFactionAllies.Contains(faction);
    }

    public bool IsHiveAllyBanned(Entity<HiveComponent> hive, EntityUid otherHive)
    {
        if (!TryComp(otherHive, out HiveSlotComponent? slot))
            return false;

        return hive.Comp.BannedHiveSlots.Contains(slot.Position);
    }

    public void SetFactionAlly(Entity<HiveComponent> hive, ProtoId<NpcFactionPrototype> faction, bool allied)
    {
        if (hive.Comp.AlliedFactions.Contains(faction) == allied)
            return;

        if (allied && IsFactionAllyBanned(hive, faction))
            return;

        if (allied)
            hive.Comp.AlliedFactions.Add(faction);
        else
            hive.Comp.AlliedFactions.Remove(faction);

        Dirty(hive);

        if (hive.Comp.CurrentQueen != null)
        {
            var selfMsg = allied
                ? $"Our Queen set up an alliance with {faction.Id}!"
                : $"Our Queen broke the alliance with {faction.Id}!";
            _xenoAnnounce.AnnounceToHive(EntityUid.Invalid, hive.Owner, selfMsg);
        }

        var ev = new HiveFactionAllyChangedEvent(hive.Owner, faction, allied);
        RaiseLocalEvent(ref ev);
    }

    public void SetHiveAlly(Entity<HiveComponent> hive, EntityUid otherHive, bool allied)
    {
        if (hive.Comp.AlliedHives.Contains(otherHive) == allied)
            return;

        if (allied && IsHiveAllyBanned(hive, otherHive))
            return;

        if (allied)
            hive.Comp.AlliedHives.Add(otherHive);
        else
            hive.Comp.AlliedHives.Remove(otherHive);

        Dirty(hive);

        var hasQueen = hive.Comp.CurrentQueen != null;
        if (hasQueen)
        {
            var selfMsg = allied
                ? $"Our Queen set up an alliance with {Name(otherHive)}!"
                : $"Our Queen broke the alliance with {Name(otherHive)}!";
            _xenoAnnounce.AnnounceToHive(EntityUid.Invalid, hive.Owner, selfMsg);
        }

        if (!_query.TryComp(otherHive, out var otherHiveComp) ||
            otherHiveComp.CurrentQueen == null && !otherHiveComp.AllowNoQueenActions)
        {
            return;
        }

        if (allied)
        {
            _xenoAnnounce.AnnounceToHive(EntityUid.Invalid, otherHive, $"We sense that {Name(hive.Owner)}{(hasQueen ? " Queen" : "")} set up an alliance with us!");
            return;
        }

        _xenoAnnounce.AnnounceToHive(EntityUid.Invalid, otherHive, $"We sense that {Name(hive.Owner)}{(hasQueen ? " Queen" : "")} broke the alliance with us!");

        if (otherHiveComp.AlliedHives.Contains(hive.Owner))
            SetHiveAlly((otherHive, otherHiveComp), hive.Owner, false);
    }

    public bool IsFactionAllied(Entity<HiveComponent> hive, ProtoId<NpcFactionPrototype> faction)
    {
        return hive.Comp.AlliedFactions.Contains(faction);
    }

    public bool IsHiveAllied(Entity<HiveComponent> hive, EntityUid otherHive)
    {
        return hive.Comp.AlliedHives.Contains(otherHive);
    }
}

[ByRefEvent]
public readonly record struct HiveFactionAllyChangedEvent(EntityUid Hive, ProtoId<NpcFactionPrototype> Faction, bool Allied);

/// <summary>
/// Raised on an entity after its hive is changed.
/// </summary>
[ByRefEvent]
public record struct HiveChangedEvent(Entity<HiveComponent>? Hive, EntityUid? OldHive);
