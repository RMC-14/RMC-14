using System.Collections.Immutable;
using Content.Shared._RMC14.Areas;
using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.Bioscan;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Communications;
using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.GameTicking;
using Content.Shared._RMC14.Map;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.PlayTimeTracking;
using Content.Shared._RMC14.Repairable;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Xenonids.Announce;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Shared._RMC14.Xenonids.ManageHive.Boons;

public sealed partial class HiveBoonSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private AreaSystem _area = default!;
    [Dependency] private IComponentFactory _compFactory = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private DialogSystem _dialog = default!;
    [Dependency] private SharedGameTicker _gameTicker = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private SharedMarineAnnounceSystem _marineAnnounce = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedRMCGameTickerSystem _rmcGameTicker = default!;
    [Dependency] private RMCMapSystem _rmcMap = default!;
    [Dependency] private RMCPlanetSystem _rmcPlanet = default!;
    [Dependency] private SharedRMCPlayTimeManager _rmcPlaytime = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedXenoAnnounceSystem _xenoAnnounce = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private const int KingFinalistCount = 2;

    private static readonly EntProtoId<HiveBoonDefinitionComponent> KingBoonId = "RMCHiveBoonKing";
    private static readonly EntProtoId<HiveKingCocoonComponent> KingCocoonId = "RMCHiveCocoonKing";

    public ImmutableArray<(EntityPrototype Prototype, HiveBoonDefinitionComponent Component)> Boons
    {
        get;
        private set;
    } = ImmutableArray<(EntityPrototype Prototype, HiveBoonDefinitionComponent Component)>.Empty;

    private int _aliveMarineRequirement;
    private TimeSpan _royalResinEvery;
    public TimeSpan CommunicationTowerXenoTakeoverTime { get; private set; }
    private TimeSpan _kingVoteCandidateTimeRequired;
    private TimeSpan _kingFirstWarningTime;
    private TimeSpan _kingVoteStartTime;
    private TimeSpan _kingVoteAskCandidatesTime;
    private TimeSpan _kingVoteStartHatchingTime;

    private EntityQuery<ExcludedFromKingVoteComponent> _excludedFromKingVoteQuery;

    public override void Initialize()
    {
        _excludedFromKingVoteQuery = GetEntityQuery<ExcludedFromKingVoteComponent>();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        SubscribeLocalEvent<HiveBoonActivateFireResistanceEvent>(OnActivateFireResistance);
        SubscribeLocalEvent<HiveBoonActivateLarvaSurgeEvent>(OnActivateLarvaSurge);
        SubscribeLocalEvent<HiveBoonActivateKingEvent>(OnActivateKing);
        SubscribeLocalEvent<HiveBoonActivateEvolutionEvent>(OnActivateEvolution);
        SubscribeLocalEvent<HiveBoonActivateAggressionEvent>(OnActivateAggression);

        SubscribeLocalEvent<GetMeleeDamageEvent>(OnGetMeleeDamage);

        SubscribeLocalEvent<XenoComponent, RMCGetFireImmunityEvent>(OnGetTileFireImmunity);
        SubscribeLocalEvent<XenoComponent, GetIgnitionImmunityEvent>(OnGetTileFireIgnitionImmunity);
        SubscribeLocalEvent<XenoComponent, HiveKingVoteDialogEvent>(OnKingVote);

        SubscribeLocalEvent<HiveClusterComponent, ExaminedEvent>(OnClusterExamined);
        SubscribeLocalEvent<HiveClusterComponent, AfterEntityWeedingEvent>(OnClusterAfterWeeding);

        SubscribeLocalEvent<HivePylonComponent, ExaminedEvent>(OnPylonExamined);
        SubscribeLocalEvent<HivePylonComponent, EntityTerminatingEvent>(OnPylonTerminating);

        SubscribeLocalEvent<CommunicationsTowerComponent, CommunicationsTowerStateChangedEvent>(OnTowerBreak);
        SubscribeLocalEvent<CommunicationsTowerComponent, RMCRepairableTargetAttemptEvent>(OnTowerRepairAttempt);

        SubscribeLocalEvent<HiveKingCocoonComponent, EntityTerminatingEvent>(OnCocoonTerminating);

        Subs.CVar(_config,
            RMCCVars.RMCBoonsLiveMarineRequirement,
            v => _aliveMarineRequirement = v,
            true);

        Subs.CVar(_config,
            RMCCVars.RMCRoyalResinEveryMinutes,
            v => _royalResinEvery = TimeSpan.FromMinutes(v),
            true);

        Subs.CVar(_config,
            RMCCVars.RMCCommunicationTowerXenoTakeoverMinutes,
            v => CommunicationTowerXenoTakeoverTime = TimeSpan.FromMinutes(v),
            true);

        Subs.CVar(_config,
            RMCCVars.RMCKingVoteCandidateTimeRequirementHours,
            v => _kingVoteCandidateTimeRequired = TimeSpan.FromHours(v),
            true);

        Subs.CVar(_config,
            RMCCVars.RMCKingHatchingFirstWarningMinutes,
            v => _kingFirstWarningTime = TimeSpan.FromMinutes(v),
            true);

        Subs.CVar(_config,
            RMCCVars.RMCKingVoteStartTimeSeconds,
            v => _kingVoteStartTime = TimeSpan.FromSeconds(v),
            true);

        Subs.CVar(_config,
            RMCCVars.RMCKingVoteAskCandidatesTimeSeconds,
            v => _kingVoteAskCandidatesTime = TimeSpan.FromSeconds(v),
            true);

        Subs.CVar(_config,
            RMCCVars.RMCKingVoteStartHatchingTimeSeconds,
            v => _kingVoteStartHatchingTime = TimeSpan.FromSeconds(v),
            true);

        ReloadPrototypes();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs ev)
    {
        if (ev.WasModified<EntityPrototype>())
            ReloadPrototypes();
    }

    private void OnActivateFireResistance(HiveBoonActivateFireResistanceEvent ev)
    {
        EnsureComp<HiveBoonFireImmunityComponent>(ev.Boon);
        _xenoAnnounce.AnnounceSameHiveDefaultSound(ev.Boon, "The Queen has imbued us with flame-resistant chitin for 5 minutes.");
    }

    private void OnActivateLarvaSurge(HiveBoonActivateLarvaSurgeEvent ev)
    {
        _hive.ChangeBurrowedLarva(ev.Hive, 5);
        _xenoAnnounce.AnnounceSameHiveDefaultSound(ev.Boon, "The Queen has awakened 5 extra burrowed larva to join the hive!");
    }

    private void OnActivateEvolution(HiveBoonActivateEvolutionEvent ev)
    {
        _xenoAnnounce.AnnounceSameHiveDefaultSound(ev.Boon, "The Queen has hastened our growth. We will mature far quicker!");
    }

    private void OnActivateAggression(HiveBoonActivateAggressionEvent ev)
    {
        _xenoAnnounce.AnnounceSameHiveDefaultSound(ev.Boon, "The Queen has sharpened our claws. Our strikes will land far harder!");
    }

    private void OnActivateKing(HiveBoonActivateKingEvent ev)
    {
        var pylonQuery = EntityQueryEnumerator<HivePylonComponent>();
        while (pylonQuery.MoveNext(out var uid, out _))
        {
            _area.TrySetCanOrbitalBombardRoofing(uid, false);
        }

        if (ev.Core is not { } core)
            return;

        var cocoon = SpawnAtPosition(KingCocoonId, core.ToCoordinates());
        _hive.SetHive(cocoon, ev.Hive);

        var areaName = _area.GetAreaName(core);
        _marineAnnounce.AnnounceToMarines(Loc.GetString("rmc-boon-king-announcement-marine", ("area", areaName)));
        _xenoAnnounce.AnnounceSameHiveDefaultSound(core, Loc.GetString("rmc-boon-king-announcement-xenos", ("area", areaName)));
    }

    private void OnGetTileFireImmunity(Entity<XenoComponent> xeno, ref RMCGetFireImmunityEvent ev)
    {
        var query = EntityQueryEnumerator<HiveBoonFireImmunityComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!_hive.FromSameHive(uid, xeno.Owner))
                continue;

            ev.Ignite = false;
            ev.Immune = true;
            return;
        }
    }

    private void OnGetTileFireIgnitionImmunity(Entity<XenoComponent> xeno, ref GetIgnitionImmunityEvent args)
    {
        var query = EntityQueryEnumerator<HiveBoonFireImmunityComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (_hive.FromSameHive(uid, xeno.Owner))
                args.Ignite = false;
        }
    }

    private void OnGetMeleeDamage(ref GetMeleeDamageEvent args)
    {
        if (!HasComp<XenoComponent>(args.User))
            return;

        var query = EntityQueryEnumerator<HiveBoonMeleeDamageComponent>();
        while (query.MoveNext(out var uid, out var boon))
        {
            if (!_hive.FromSameHive(uid, args.User))
                continue;

            args.Damage += new DamageSpecifier(_prototype.Index(boon.DamageGroup), boon.Amount);
        }
    }

    private void OnKingVote(Entity<XenoComponent> ent, ref HiveKingVoteDialogEvent args)
    {
        if (GetEntity(args.Cocoon) is not { Valid: true } cocoon ||
            GetEntity(args.Voted) is not { Valid: true } votedId)
        {
            return;
        }

        GetKingVotingData(ent.Owner, cocoon, out _, out var canVote);
        if (!canVote)
            return;

        GetKingVotingData(votedId, cocoon, out var canBeKing, out _);
        if (!canBeKing)
            return;

        if (!TryComp(votedId, out ActorComponent? actor))
            return;

        var vote = EnsureVote(cocoon);
        var votedUserId = actor.PlayerSession.UserId;
        vote.Comp.Votes[votedUserId] = vote.Comp.Votes.GetValueOrDefault(votedUserId) + 1;
        Dirty(vote);
    }

    private void OnPylonExamined(Entity<HivePylonComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(HivePylonComponent)))
        {
            var msg = $"[color=cyan]This will grant the hive 1 royal resin every {(int)_royalResinEvery.TotalMinutes} minutes, allowing the Queen to obtain buffs![/color]";
            args.PushMarkup(msg);
        }
    }

    private void OnPylonTerminating(Entity<HivePylonComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TryComp(ent, out TransformComponent? xform) ||
            TerminatingOrDeleted(xform.MapUid) ||
            HasComp<HiveConstructionSuppressAnnouncementsComponent>(ent))
        {
            return;
        }

        var area = _area.GetAreaName(ent);
        _marineAnnounce.AnnounceToMarines(Loc.GetString("rmc-boon-pylon-destroyed-announcement-marine", ("area", area)));
        _xenoAnnounce.AnnounceSameHiveDefaultSound(ent.Owner, $"We have lost our control of the tall's communication relay at {area}.");

        if (ent.Comp.Tower is { } tower)
        {
            _appearance.SetData(tower, WeededEntityLayers.Layer, false);
            if (TryComp(tower, out CommunicationsTowerComponent? towerComp))
            {
                towerComp.XenoControlled = false;
                Dirty(tower, towerComp);
            }
        }
    }

    private void OnClusterExamined(Entity<HiveClusterComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(HivePylonComponent)))
        {
            var msg = $"[color=cyan]If placed {(int) CommunicationTowerXenoTakeoverTime.TotalMinutes} minutes into the round, this can turn into a hive pylon when its weeds take over a telecommunications tower![/color]";
            args.PushMarkup(msg);
        }
    }

    private void OnClusterAfterWeeding(Entity<HiveClusterComponent> ent, ref AfterEntityWeedingEvent args)
    {
        if (TerminatingOrDeleted(ent) ||
            !TryComp(args.CoveredEntity, out CommunicationsTowerComponent? tower))
        {
            return;
        }

        ReplaceCluster(ent, (args.CoveredEntity, tower));
    }

    private void OnTowerBreak(Entity<CommunicationsTowerComponent> ent, ref CommunicationsTowerStateChangedEvent args)
    {
        if (ent.Comp.State != CommunicationsTowerState.Broken)
            return;

        var anchored = _rmcMap.GetAnchoredEntitiesEnumerator(ent);
        while (anchored.MoveNext(out var uid))
        {
            if (TryComp(uid, out XenoWeedsComponent? weeds) &&
                TryComp(weeds.Source, out HiveClusterComponent? cluster))
            {
                ReplaceCluster((weeds.Source.Value, cluster), ent);
            }
        }
    }

    private void OnTowerRepairAttempt(Entity<CommunicationsTowerComponent> ent, ref RMCRepairableTargetAttemptEvent args)
    {
        if (!ent.Comp.XenoControlled)
            return;

        args.Cancelled = true;
        args.Popup = $"The {Name(ent)} is entangled in resin. Impossible to interact with.";
    }

    private void OnCocoonTerminating(Entity<HiveKingCocoonComponent> ent, ref EntityTerminatingEvent args)
    {
        if (!TryComp(ent, out TransformComponent? xform) ||
            TerminatingOrDeleted(xform.MapUid) ||
            HasComp<HiveConstructionSuppressAnnouncementsComponent>(ent))
        {
            return;
        }

        var areaName = _area.GetAreaName(ent);
        _marineAnnounce.AnnounceToMarines(Loc.GetString("rmc-boon-king-announcement-stopped-marine", ("area", areaName)));
        _xenoAnnounce.AnnounceSameHiveDefaultSound(ent.Owner, Loc.GetString("rmc-boon-king-announcement-stopped-xeno"));
    }

    public bool HasEnoughAliveMarines()
    {
        if (_aliveMarineRequirement <= 0)
            return true;

        var marines = 0;
        var marineQuery = EntityQueryEnumerator<ActorComponent, MarineComponent, TransformComponent>();
        while (marineQuery.MoveNext(out var uid, out _, out _, out var xform))
        {
            if (!_rmcPlanet.IsOnPlanet(xform))
                continue;

            if (_mobState.IsIncapacitated(uid))
                continue;

            marines++;
            if (marines >= _aliveMarineRequirement)
                return true;
        }

        return false;
    }

    private void StartKingVote(Entity<HiveKingCocoonComponent> cocoon)
    {
        var options = new List<DialogOption>();
        var canVoteList = new List<EntityUid>();
        var netCocoon = GetNetEntity(cocoon);
        var xenosQuery = EntityQueryEnumerator<ActorComponent, XenoComponent>();
        while (xenosQuery.MoveNext(out var uid, out var actor, out _))
        {
            GetKingVotingData((uid, actor), cocoon, out var canBeKing, out var canVote);

            if (canBeKing)
                options.Add(new DialogOption(Name(uid), new HiveKingVoteDialogEvent(netCocoon, GetNetEntity(uid))));

            if (canVote)
                canVoteList.Add(uid);
        }

        var title = Loc.GetString("rmc-boon-king-vote-title");
        var message = Loc.GetString("rmc-boon-king-vote-message");
        foreach (var uid in canVoteList)
        {
            _dialog.OpenOptions(uid, title, options, message);
        }

        EnsureVote(cocoon);
    }

    private void GetKingVotingData(Entity<ActorComponent?> xeno, EntityUid cocoon, out bool canBeKing, out bool canVote)
    {
        canBeKing = false;
        canVote = false;
        if (!Resolve(xeno, ref xeno.Comp, false))
            return;

        if (_mobState.IsDead(xeno))
            return;

        // TODO RMC14 if banished do not count
        if (!_hive.FromSameHive(xeno.Owner, cocoon))
            return;

        if (_excludedFromKingVoteQuery.TryComp(xeno, out var excluded))
        {
            canBeKing = excluded.CanBeKing;
            canVote = excluded.CanVote;
            return;
        }

        canVote = true;

        try
        {
            if (_rmcPlaytime.GetTotalXenoPlaytime(xeno.Comp.PlayerSession) < _kingVoteCandidateTimeRequired)
                return;
        }
        catch
        {
            return;
        }

        canBeKing = true;
    }

    private List<(NetUserId User, int Votes)> GetKingCandidateOrder(HiveKingVoteComponent vote)
    {
        var candidates = new List<(NetUserId User, int Votes)>(vote.Votes.Count);
        foreach (var (user, votes) in vote.Votes)
        {
            candidates.Add((user, votes));
        }

        // Shuffle before sorting so vote order doesn't decide ties
        _random.Shuffle(candidates);
        candidates.Sort(static (a, b) => b.Votes.CompareTo(a.Votes));

        if (candidates.Count < KingFinalistCount)
            return candidates;

        var winnerIndex = _random.Next(KingFinalistCount);
        (candidates[0], candidates[winnerIndex]) = (candidates[winnerIndex], candidates[0]);

        return candidates;
    }

    public Entity<HiveKingVoteComponent> EnsureVote(EntityUid xeno)
    {
        var query = EntityQueryEnumerator<HiveKingVoteComponent>();
        while (query.MoveNext(out var voteId, out var voteComp))
        {
            if (!_hive.FromSameHive(voteId, xeno))
                continue;

            return (voteId, voteComp);
        }

        var vote = Spawn();
        var comp = EnsureComp<HiveKingVoteComponent>(vote);
        _hive.SetSameHive(xeno, vote);
        return (vote, comp);
    }

    private void ReplaceCluster(Entity<HiveClusterComponent> cluster, Entity<CommunicationsTowerComponent> tower)
    {
        if (tower.Comp.XenoControlled || tower.Comp.State != CommunicationsTowerState.Broken)
            return;

        if (_gameTicker.RoundDuration() < CommunicationTowerXenoTakeoverTime)
            return;

        var newWeedSource = SpawnAtPosition(cluster.Comp.TowerReplaceWith, cluster.Owner.ToCoordinates());
        _hive.SetSameHive(cluster.Owner, newWeedSource);

        _appearance.SetData(tower, WeededEntityLayers.Layer, true);
        tower.Comp.XenoControlled = true;
        Dirty(tower);

        if (TryComp(newWeedSource, out HivePylonComponent? pylon))
        {
            pylon.Tower = tower;
            pylon.NextRoyalResin = _timing.CurTime + _royalResinEvery;
            Dirty(newWeedSource, pylon);

            var areaName = _area.GetAreaName(tower);
            _marineAnnounce.AnnounceToMarines(Loc.GetString("rmc-boon-pylon-announcement-marine", ("area", areaName)));
            _xenoAnnounce.AnnounceSameHiveDefaultSound(newWeedSource, $"We have harnessed the tall's communication relay at {areaName}.\n\nWe will now grow royal resin from this pylon. Hold it!");
        }

        if (!TryComp(newWeedSource, out XenoWeedsComponent? newWeedSourceComp) ||
            !TryComp(cluster, out XenoWeedsComponent? oldWeeds))
        {
            return;
        }

        foreach (var curWeed in oldWeeds.Spread)
        {
            var curWeedComp = EnsureComp<XenoWeedsComponent>(curWeed);
            curWeedComp.Range = newWeedSourceComp.Range;
            curWeedComp.Source = newWeedSource;
            newWeedSourceComp.Spread.Add(curWeed);
        }

        oldWeeds.Spread.Clear();
        Dirty(cluster, oldWeeds);

        RemComp<XenoWeedsSpreadingComponent>(newWeedSource);
        QueueDel(cluster);
    }

    public void TryActivateBoon(Entity<ManageHiveComponent> manage, EntProtoId<HiveBoonDefinitionComponent> boon)
    {
        if (!_prototype.TryIndex(boon, out var boonProto) ||
            !boonProto.TryComp(out HiveBoonDefinitionComponent? boonComp, _compFactory))
        {
            return;
        }

        if (_hive.GetHive(manage.Owner) is not { } hive)
            return;

        var boons = EnsureBoons(hive);
        if (boons.Comp.RoyalResin < boonComp.Cost)
        {
            var msg = Loc.GetString("rmc-boon-not-enough-royal-resin",
                ("cost", boonComp.Cost),
                ("current", boons.Comp.RoyalResin));
            _popup.PopupCursor(msg, manage, PopupType.MediumCaution);
            return;
        }

        var pylons = 0;
        var pylonQuery = EntityQueryEnumerator<HivePylonComponent>();
        while (pylonQuery.MoveNext(out var uid, out _))
        {
            if (_hive.FromSameHive(uid, manage.Owner))
                pylons++;
        }

        if (pylons < boonComp.Pylons)
        {
            var msg = Loc.GetString("rmc-boon-not-enough-pylons",
                ("cost", boonComp.Pylons),
                ("current", pylons));
            _popup.PopupCursor(msg, manage, PopupType.MediumCaution);
            return;
        }

        if (!TryGetUnlockAt(boons, boonProto.ID, out var unlockAt))
            return;

        if (_gameTicker.RoundDuration() < unlockAt)
        {
            var msg = Loc.GetString("rmc-boon-not-enough-time");
            _popup.PopupCursor(msg, manage, PopupType.MediumCaution);
            return;
        }

        if (!HasEnoughAliveMarines())
        {
            var msg = Loc.GetString("rmc-boon-not-enough-marines");
            _popup.PopupCursor(msg, manage, PopupType.MediumCaution);
            return;
        }

        if (boonComp.NoLivingKing)
        {
            var kingQuery = EntityQueryEnumerator<HiveBoonKingComponent>();
            while (kingQuery.MoveNext(out var uid, out _))
            {
                if (!_mobState.IsDead(uid) &&
                    _hive.FromSameHive(manage.Owner, uid))
                {
                    var msg = Loc.GetString("rmc-boon-only-one-king");
                    _popup.PopupCursor(msg, manage, PopupType.MediumCaution);
                    return;
                }
            }
        }

        if (boonComp.RequiresCore && _hive.GetHiveCore(hive) == null)
        {
            var msg = Loc.GetString("rmc-boon-requires-core");
            _popup.PopupCursor(msg, manage, PopupType.MediumCaution);
            return;
        }

        var time = _timing.CurTime;
        if (boons.Comp.UsedAt.TryGetValue(boonProto.ID, out var usedAt))
        {
            var cooldownLeft = usedAt + boonComp.Cooldown - time;
            if (cooldownLeft > TimeSpan.Zero)
            {
                var msg = Loc.GetString("rmc-boon-on-cooldown",
                    ("boon", boonProto.Name),
                    ("minutes", (int) cooldownLeft.TotalMinutes));
                _popup.PopupCursor(msg, manage, PopupType.MediumCaution);
                return;
            }
        }

        if (boonComp.DuplicateId is { } duplicateId &&
            boons.Comp.Active.TryGetValue(duplicateId, out var activeBoonId) &&
            !TerminatingOrDeleted(activeBoonId))
        {
            var msg = Loc.GetString("rmc-boon-duplicate-active", ("boon", Name(activeBoonId)));
            _popup.PopupCursor(msg, manage, PopupType.MediumCaution);
            return;
        }

        if (!boonComp.Reusable && boons.Comp.UsedAt.ContainsKey(boonProto.ID))
        {
            var msg = Loc.GetString("rmc-boon-not-reusable", ("boon", boonProto.Name));
            _popup.PopupCursor(msg, manage, PopupType.MediumCaution);
            return;
        }

        if (boonComp.Event == null)
            return;

        var ev = (HiveBoonEvent?) _serialization.CreateCopy((object) boonComp.Event, notNullableOverride: true);
        if (ev == null)
            return;

        boons.Comp.UsedAt[boonProto.ID] = time;
        boons.Comp.RoyalResin = Math.Max(0, boons.Comp.RoyalResin - boonComp.Cost);

        var boonEnt = Spawn(boonProto.ID, MapCoordinates.Nullspace);
        _hive.SetSameHive(manage.Owner, boonEnt);

        EnsureComp<TimedDespawnComponent>(boonEnt).Lifetime = (float) boonComp.Duration.TotalSeconds;

        boons.Comp.Active[boonProto.ID] = boonEnt;
        Dirty(boons, boons.Comp);

        ev.Boon = boonEnt;
        ev.Hive = hive;
        ev.Core = _hive.GetHiveCore(hive);
        RaiseLocalEvent((object) ev);
    }

    private bool TryGetUnlockAt(Entity<HiveBoonsComponent> boons, EntProtoId<HiveBoonDefinitionComponent> boonId, out TimeSpan unlockAt)
    {
        if (!_prototype.TryIndex(boonId, out var boon) ||
            !boon.TryComp(out HiveBoonDefinitionComponent? boonComp, _compFactory))
        {
            unlockAt = TimeSpan.Zero;
            return false;
        }

        if (boons.Comp.UnlockAt.TryGetValue(boonId, out unlockAt))
            return true;

        unlockAt = boonComp.UnlockAt;
        if (boonComp.UnlockAtRandomAdd != TimeSpan.Zero)
            unlockAt += _random.Next(TimeSpan.Zero, boonComp.UnlockAtRandomAdd);

        boons.Comp.UnlockAt[boonId] = unlockAt;
        Dirty(boons);
        return true;
    }

    public Entity<HiveBoonsComponent> EnsureBoons(Entity<HiveComponent> hive)
    {
        var boons = EnsureComp<HiveBoonsComponent>(hive);
        return (hive, boons);
    }

    private void ReloadPrototypes()
    {
        var boons = ImmutableArray.CreateBuilder<(EntityPrototype Prototype, HiveBoonDefinitionComponent Component)>();
        foreach (var prototype in _prototype.EnumeratePrototypes<EntityPrototype>())
        {
            if (!prototype.TryComp(out HiveBoonDefinitionComponent? comp, _compFactory))
                continue;

            boons.Add((prototype, comp));
        }

        boons.Sort((a, b) => string.Compare(a.Prototype.Name, b.Prototype.Name, StringComparison.InvariantCultureIgnoreCase));
        Boons = boons.ToImmutable();
    }

    private void GainResin()
    {
        try
        {
            var time = _timing.CurTime;
            var pylons = EntityQueryEnumerator<HivePylonComponent>();
            while (pylons.MoveNext(out var uid, out var pylon))
            {
                if (pylon.NextRoyalResin >= time)
                    continue;

                pylon.NextRoyalResin = time + _royalResinEvery;
                Dirty(uid, pylon);

                if (_hive.GetHive(uid) is not { } hive)
                    continue;

                var boons = EnsureBoons(hive);
                boons.Comp.RoyalResin = Math.Clamp(boons.Comp.RoyalResin + 1, 0, boons.Comp.RoyalResinMax);
            }
        }
        catch (Exception e)
        {
            Log.Error($"Error gaining royal resin:\n{e}");
        }
    }

    public override void Update(float frameTime)
    {
        if (_net.IsClient)
            return;

        AnnounceKingUnlock();
        GainResin();

        var cocoonQuery = EntityQueryEnumerator<HiveKingCocoonComponent>();
        while (cocoonQuery.MoveNext(out var cocoonId, out var cocoonComp))
        {
            var pylons = 0;
            var pylonQuery = EntityQueryEnumerator<HivePylonComponent>();
            while (pylonQuery.MoveNext(out var pylonId, out _))
            {
                if (!_hive.FromSameHive(cocoonId, pylonId))
                    continue;

                pylons++;
            }

            if (pylons >= cocoonComp.RequiredPylons)
            {
                if (cocoonComp.LastPylons < cocoonComp.RequiredPylons)
                {
                    var areaName = _area.GetAreaName(cocoonId);
                    _marineAnnounce.AnnounceToMarines(Loc.GetString("rmc-boon-king-announcement-resumed-marine",
                        ("area", areaName)));
                    _xenoAnnounce.AnnounceSameHiveDefaultSound(cocoonId, Loc.GetString("rmc-boon-king-announcement-resumed-xeno"));
                }

                cocoonComp.LastPylons = pylons;
                pylonQuery = EntityQueryEnumerator<HivePylonComponent>();
                while (pylonQuery.MoveNext(out var pylonId, out _))
                {
                    if (!_hive.FromSameHive(cocoonId, pylonId))
                        continue;

                    _area.TrySetCanOrbitalBombardRoofing(pylonId, false);
                }
            }
            else
            {
                if (cocoonComp.LastPylons >= cocoonComp.RequiredPylons)
                {
                    var areaName = _area.GetAreaName(cocoonId);
                    _marineAnnounce.AnnounceToMarines(Loc.GetString("rmc-boon-king-announcement-paused-marine",
                        ("area", areaName)));
                    _xenoAnnounce.AnnounceSameHiveDefaultSound(cocoonId, Loc.GetString("rmc-boon-king-announcement-paused-xeno"));
                }

                cocoonComp.LastPylons = pylons;
                return;
            }

            cocoonComp.TimeLeft -= TimeSpan.FromSeconds(frameTime);

            if (cocoonComp.TimeLeft > _kingVoteStartTime && !HasEnoughAliveMarines())
            {
                cocoonComp.TimeLeft = _kingVoteStartTime;
                cocoonComp.FirstWarning = true;
                Dirty(cocoonId, cocoonComp);
            }

            if (cocoonComp.TimeLeft <= _kingFirstWarningTime &&
                !cocoonComp.FirstWarning)
            {
                cocoonComp.FirstWarning = true;
                Dirty(cocoonId, cocoonComp);

                var areaName = _area.GetAreaName(cocoonId);
                _marineAnnounce.AnnounceToMarines(Loc.GetString("rmc-boon-king-announcement-minutes-marine", ("area", areaName), ("minutes", (int) cocoonComp.TimeLeft.TotalMinutes + 1)));
                _xenoAnnounce.AnnounceSameHiveDefaultSound(cocoonId, Loc.GetString("rmc-boon-king-announcement-minutes-xeno", ("minutes", (int) cocoonComp.TimeLeft.TotalMinutes + 1)));
            }

            if (cocoonComp.TimeLeft > _kingVoteStartTime)
                continue;

            if (!cocoonComp.VoteStarted)
            {
                cocoonComp.VoteStarted = true;
                Dirty(cocoonId, cocoonComp);
                StartKingVote((cocoonId, cocoonComp));
            }

            if (cocoonComp.TimeLeft > _kingVoteStartHatchingTime)
                continue;

            if (!cocoonComp.FinalWarning)
            {
                cocoonComp.FinalWarning = true;
                Dirty(cocoonId, cocoonComp);

                var areaName = _area.GetAreaName(cocoonId);
                _marineAnnounce.AnnounceToMarines(Loc.GetString("rmc-boon-king-announcement-seconds-marine",
                    ("area", areaName),
                    ("seconds", (int) cocoonComp.TimeLeft.TotalSeconds + 1)));
                _xenoAnnounce.AnnounceSameHiveDefaultSound(cocoonId,
                    Loc.GetString("rmc-boon-king-announcement-seconds-xeno",
                        ("seconds", (int) cocoonComp.TimeLeft.TotalSeconds + 1)));
            }

            if (cocoonComp.TimeLeft > TimeSpan.Zero)
                continue;

            var vote = EnsureVote(cocoonId);
            var candidates = GetKingCandidateOrder(vote.Comp);

            var king = SpawnAtPosition(cocoonComp.Spawn, cocoonId.ToCoordinates());
            _hive.SetSameHive(cocoonId, king);
            EnsureComp<HiveConstructionSuppressAnnouncementsComponent>(cocoonId);

            // Audio
            // RMC14 TODO Change RMCHijackSongComponent to something more generic. Having a component that
            // exists only to adjust volume of music tied to the hijack volume slider is not ideal.
            var song = _audio.PlayGlobal(cocoonComp.KingMusic, Filter.Broadcast(), true);
            if (song?.Entity is { } songEnt)
                EnsureComp<RMCHijackSongComponent>(songEnt);

            QueueDel(cocoonId);

            foreach (var (user, _) in candidates)
            {
                _mind.ControlMob(user, king);
                if (TryComp(king, out ActorComponent? actor) && actor.PlayerSession.UserId == user)
                {
                    QueueDel(vote);

                    var areaName = _area.GetAreaName(cocoonId);
                    _marineAnnounce.AnnounceToMarines(Loc.GetString("rmc-boon-king-announcement-hatch-marine",
                        ("area", areaName)));
                    _xenoAnnounce.AnnounceSameHiveDefaultSound(cocoonId, Loc.GetString("rmc-boon-king-announcement-hatch-xeno"));
                    return;
                }
            }
        }
    }

    private void AnnounceKingUnlock()
    {
        try
        {
            if (_net.IsClient)
                return;

            if (!_rmcGameTicker.ServerOnlyIsInRound())
                return;

            var query = EntityQueryEnumerator<HiveComponent>();
            while (query.MoveNext(out var uid, out var hive))
            {
                var boons = EnsureBoons((uid, hive));
                if (boons.Comp.KingAnnounced)
                    continue;

                if (!TryGetUnlockAt(boons, KingBoonId, out var unlockAt) ||
                    _gameTicker.RoundDuration() < unlockAt)
                {
                    continue;
                }

                boons.Comp.KingAnnounced = true;
                Dirty(boons);

                var sound = new BioscanComponent().XenoSound;
                _xenoAnnounce.AnnounceToHive(default, uid, "The hive is now ready to begin hatching His Grace, the King, if we gain control of both tall hivemind towers.", sound);
            }
        }
        catch (Exception e)
        {
            Log.Error($"Error announcing king unlock:\n{e}");
        }
    }
}
