using Content.Server._RMC14.Announce;
using Content.Server.Destructible;
using Content.Server.GameTicking;
using Content.Shared._RMC14.Admin;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Chat;
using Content.Shared._RMC14.Explosion;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Sprite;
using Content.Shared._RMC14.Synth;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared.Chat;
using Content.Shared.Coordinates;
using Content.Shared.Damage;
using Content.Shared.GameTicking;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Robust.Server.Audio;
using Robust.Server.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Timing;
using IConfigurationManager = Robust.Shared.Configuration.IConfigurationManager;
using Content.Shared._RMC14.Rules;
using Content.Server._RMC14.Rules.DistressSignal;
using System.Linq;

namespace Content.Server._RMC14.Xenonids.Hive;

public sealed partial class XenoHiveSystem : SharedXenoHiveSystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private CMDistressSignalRuleSystem _distressSignal = default!;
    [Dependency] private IComponentFactory _compFactory = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private XenoHiveSystem _hive = default!;
    [Dependency] private MetaDataSystem _metaData = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private SharedRMCChatSystem _rmcChat = default!;
    [Dependency] private SharedRMCSpriteSystem _rmcSprite = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private TransformSystem _transform = default!;
    [Dependency] private XenoAnnounceSystem _xenoAnnounce = default!;

    private readonly List<string> _announce = [];
    private readonly EntProtoId _defaultHive = "CMXenoHive";

    private TimeSpan _lateJoinsPerBurrowedAdjustmentThreshold;
    private float _lateJoinsPerBurrowedAdjustment;
    private float _lateJoinsPerBurrowedMinimum;
    private float _marinesPerXeno;

    private const int InvinciblePer = 10;
    private readonly List<Entity<InvincibleHiveStructureComponent>> _invincibles = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundstartPlayersSpawnedEvent>(OnRoundstartPlayersSpawned);
        SubscribeLocalEvent<PlayerSpawnCompleteEvent>(OnPlayerSpawnComplete);

        SubscribeLocalEvent<HijackBurrowedSurgeComponent, ComponentStartup>(OnBurrowedSurgeStartup);
        SubscribeLocalEvent<HijackBurrowedSurgeComponent, ComponentShutdown>(OnBurrowedSurgeShutdown);

        SubscribeLocalEvent<InvincibleHiveStructureComponent, MapInitEvent>(OnInvincibleMapInit);

        Subs.CVar(_config,
            RMCCVars.RMCLateJoinsPerBurrowedAdjustmentThresholdMinutes,
            v => _lateJoinsPerBurrowedAdjustmentThreshold = TimeSpan.FromMinutes(v),
            true);
        Subs.CVar(_config, RMCCVars.RMCLateJoinsPerBurrowedAdjustment, v => _lateJoinsPerBurrowedAdjustment = v, true);
        Subs.CVar(_config, RMCCVars.RMCLateJoinsPerBurrowedMinimum, v => _lateJoinsPerBurrowedMinimum = v, true);
        Subs.CVar(_config, RMCCVars.CMMarinesPerXeno, v => _marinesPerXeno = v, true);
    }

    public void OnRoundstartPlayersSpawned(RoundstartPlayersSpawnedEvent ev)
    {
        if (!_distressSignal.TryGetActiveRule(out var rule))
            return;

        var playerWeights = _distressSignal.GetRoleWeights(ev.ProcessedPlayers);
        var (xenoCount, remainder) = _distressSignal.GetRoundstartXenoCount(playerWeights);

        // Give xenos burrowed larva for every missing xeno.
        var xenoAssignment = ev.JobAssignments[rule.XenoSelectableJob][0];
        var assignedXenos = xenoAssignment.AssignedPlayers.Count;

        _hive.ChangeBurrowedLarva(xenoCount - assignedXenos);

        // Add any remainder marine weight to the late join counter for each hive
        var hives = EntityQueryEnumerator<HiveComponent>();
        while (hives.MoveNext(out var uid, out var hive))
        {
            if (!hive.LateJoinGainLarva)
                continue;

            hive.LateJoinMarines = remainder;
        }
    }

    private void OnPlayerSpawnComplete(PlayerSpawnCompleteEvent ev)
    {
        if (!ev.LateJoin || !HasComp<MarineComponent>(ev.Mob))
            return;

        if (HasComp<RMCAdminSpawnedComponent>(ev.Mob))
            return;

        if (ev.JobId is not { } jobId ||
            !_prototypes.TryIndex(jobId, out JobPrototype? job) ||
            job.RoleWeight <= 0)
        {
            return;
        }

        var time = _timing.CurTime;
        var lateJoinsPer = _marinesPerXeno;
        if (time >= _lateJoinsPerBurrowedAdjustmentThreshold)
            lateJoinsPer += _lateJoinsPerBurrowedAdjustment;
        lateJoinsPer = Math.Max(lateJoinsPer, _lateJoinsPerBurrowedMinimum);

        var hives = EntityQueryEnumerator<HiveComponent>();
        while (hives.MoveNext(out var uid, out var hive))
        {
            if (!hive.LateJoinGainLarva)
                continue;

            hive.LateJoinMarines += job.RoleWeight;
            if (hive.LateJoinMarines < lateJoinsPer)
                continue;

            hive.LateJoinMarines -= lateJoinsPer;
            if (hive.BurrowedLarvaDebt > 0)
                ChangeBurrowedLarvaDebt((uid, hive), -1);
            else
                ChangeBurrowedLarva((uid, hive), 1);
        }
    }

    private void OnBurrowedSurgeStartup(Entity<HijackBurrowedSurgeComponent> hive, ref ComponentStartup args)
    {
        _xenoAnnounce.AnnounceToHive(EntityUid.Invalid, hive, Loc.GetString("rmc-xeno-burrowed-surge-start"));
    }

    private void OnBurrowedSurgeShutdown(Entity<HijackBurrowedSurgeComponent> hive, ref ComponentShutdown args)
    {
        _xenoAnnounce.AnnounceToHive(EntityUid.Invalid, hive, Loc.GetString("rmc-xeno-burrowed-surge-end"));
    }

    private void OnInvincibleMapInit(Entity<InvincibleHiveStructureComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.ReplaceAt = _timing.CurTime + ent.Comp.Duration;
        Dirty(ent);

        RemComp<DamageableComponent>(ent);
        RemComp<DestructibleComponent>(ent);
        RemComp<RMCWallExplosionDeletableComponent>(ent);
        RemComp<XenoConstructionRequiresSupportComponent>(ent);

        if (ent.Comp.BlockerId != null)
            ent.Comp.Blocker = SpawnAttachedTo(ent.Comp.BlockerId, ent.Owner.ToCoordinates());

        _rmcSprite.SetColor(ent.Owner, ent.Comp.Color);
    }

    /// <summary>
    /// Create a new hive with a name.
    /// </summary>
    public EntityUid CreateHive(string name, EntProtoId? proto = null)
    {
        var ent = Spawn(proto ?? _defaultHive);
        _metaData.SetEntityName(ent, name);
        return ent;
    }

    public void EvoScreech(HiveComponent hive)
    {
        if (hive.CurrentQueen is not { } queen)
            return;

        // Get the map that the queen is on
        var map = _transform.GetMapId(queen);
        var mapFilter = Filter.BroadcastMap(map);

        foreach (var session in mapFilter.Recipients)
        {
            if (session.AttachedEntity is not { } recipient)
                continue;

            if (HasComp<XenoComponent>(recipient))
                continue;

            var popupText = Loc.GetString(HasComp<SynthComponent>(recipient)
                ? "rmc-hive-supports-castes-synth"
                : "rmc-hive-supports-castes-human");

            popupText = $"[bold][font size=24][color=red]\n{popupText}\n[/color][/font][/bold]";

            _audio.PlayEntity(hive.MarineAnnounceSound, recipient, recipient);
            _rmcChat.ChatMessageToOne(ChatChannel.Radio, popupText, popupText, default, false, session.Channel);
        }
    }

    private void UpdateHives()
    {
        var roundTime = _gameTicker.RoundDuration();
        var hives = EntityQueryEnumerator<HiveComponent>();
        while (hives.MoveNext(out var hiveId, out var hive))
        {
            _announce.Clear();

            for (var i = 0; i < hive.AnnouncementsLeft.Count; i++)
            {
                var left = hive.AnnouncementsLeft[i];
                if (roundTime < left)
                    continue;

                if (hive.Unlocks.TryGetValue(left, out var unlocks))
                {
                    foreach (var unlock in unlocks)
                    {
                        hive.AnnouncedUnlocks.Add(unlock);

                        if (_prototypes.TryIndex(unlock, out var prototype))
                            _announce.Add(prototype.Name);
                    }
                }

                hive.AnnouncementsLeft.RemoveAt(i);
                i--;
                Dirty(hiveId, hive);
            }

            if (_announce.Count > 0)
            {
                var popup = Loc.GetString("rmc-hive-supports-castes", ("castes", string.Join(", ", _announce)));
                _xenoAnnounce.AnnounceToHive(EntityUid.Invalid, hiveId, popup, hive.AnnounceSound, PopupType.Large);
                EvoScreech(hive);
            }

            if (!hive.AnnouncedQueenDeathCooldownOver && hive.CurrentQueen == null && hive.NewQueenAt.HasValue && _timing.CurTime >= hive.NewQueenAt.Value)
            {
                var queenPopup = Loc.GetString("rmc-queen-death-cooldown-over");
                _xenoAnnounce.AnnounceToHive(EntityUid.Invalid, hiveId, queenPopup, hive.AnnounceSound);
                hive.AnnouncedQueenDeathCooldownOver = true;
                Dirty(hiveId, hive);
            }

            //No queen has been picked they have 1 minutes to pick a queeen before hive goes feral
            if (!hive.AnnouncedNoQueenCooldownOver && hive.CurrentQueen == null && hive.NewQueenAt.HasValue && _timing.CurTime >= hive.NewQueenAt.Value + hive.NoQueenAlertTime)
            {
                var noQueenPopup = Loc.GetString("rmc-no-queen-warning");
                _xenoAnnounce.AnnounceToHive(EntityUid.Invalid, hiveId, noQueenPopup, hive.AnnounceSound);
                hive.AnnouncedNoQueenCooldownOver = true;
                Dirty(hiveId, hive);
            }

            if (!hive.AnnouncedHiveCoreCooldownOver && hive.NewCoreAt.HasValue && _timing.CurTime >= hive.NewCoreAt)
            {
                var corePopup = Loc.GetString("rmc-hive-core-cooldown-over");
                _xenoAnnounce.AnnounceToHive(EntityUid.Invalid, hiveId, corePopup, hive.AnnounceSound);
                hive.AnnouncedHiveCoreCooldownOver = true;
                Dirty(hiveId, hive);
            }
        }
    }

    private void UpdateBurrowedSurge()
    {
        var time = _timing.CurTime;
        var surge = EntityQueryEnumerator<HijackBurrowedSurgeComponent, HiveComponent>();
        while (surge.MoveNext(out var id, out var burrowed, out var hive))
        {
            if (time < burrowed.NextSurgeAt)
                continue;

            if (GetHiveCore((id, hive)) == null)
            {
                //Reset time between if no core
                if (burrowed.SurgeEvery != burrowed.ResetSurgeTime)
                    burrowed.SurgeEvery = burrowed.ResetSurgeTime;
                continue;
            }

            ChangeBurrowedLarva((id, hive), 1);
            burrowed.PooledLarva--;
            if (burrowed.PooledLarva < 1)
                RemCompDeferred<HijackBurrowedSurgeComponent>(id);

            if (burrowed.SurgeEvery > burrowed.MinSurgeTime)
                burrowed.SurgeEvery -= burrowed.ReduceSurgeBy;

            burrowed.NextSurgeAt = time + burrowed.SurgeEvery;
        }
    }

    private void UpdateInvincible()
    {
        if (_invincibles.Count == 0)
        {
            var time = _timing.CurTime;
            var query = EntityQueryEnumerator<InvincibleHiveStructureComponent>();
            while (query.MoveNext(out var uid, out var comp))
            {
                if (time < comp.ReplaceAt)
                    continue;

                _invincibles.Add((uid, comp));
            }
        }

        try
        {
            var i = 0;
            for (var j = _invincibles.Count - 1; j >= 0; j--)
            {
                if (i++ > InvinciblePer)
                    break;

                var ent = _invincibles[j];
                _invincibles.RemoveAt(j);

                if (TerminatingOrDeleted(ent))
                    continue;

                RemCompDeferred<InvincibleHiveStructureComponent>(ent);
                QueueDel(ent.Comp.Blocker);

                _rmcSprite.SetColor(ent.Owner, Color.White);

                if (!_prototypes.TryIndex(ent.Comp.Replace, out var replace))
                    continue;

                _metaData.SetEntityName(ent, replace.Name);

                if (replace.TryComp(out DamageableComponent? damageable, _compFactory))
                    AddComp(ent, _serialization.CreateCopy(damageable, notNullableOverride: true), true);

                if (replace.TryComp(out DestructibleComponent? destructible, _compFactory))
                    AddComp(ent, _serialization.CreateCopy(destructible, notNullableOverride: true), true);

                if (replace.TryComp(out RMCWallExplosionDeletableComponent? wallDeletable, _compFactory))
                    AddComp(ent, _serialization.CreateCopy(wallDeletable, notNullableOverride: true), true);

                if (replace.TryComp(out XenoConstructionRequiresSupportComponent? requiresSupport, _compFactory))
                    AddComp(ent, _serialization.CreateCopy(requiresSupport, notNullableOverride: true), true);
            }
        }
        catch (Exception e)
        {
            Log.Error($"Error processing {nameof(InvincibleHiveStructureComponent)}:\n{e}");
        }
    }

    protected override void OnAutoAssignHiveAdded(Entity<AutoAssignHiveComponent> ent, ref ComponentStartup args)
    {
        base.OnAutoAssignHiveAdded(ent, ref args);

        if (!ent.Comp.CreateIfMissing || HasHive(ent.Owner))
            return;

        var newHive = CreateHive(ent.Comp.Hive);
        SetHive(ent.Owner, newHive);
    }

    public override void Update(float frameTime)
    {
        if (_gameTicker.RunLevel != GameRunLevel.InRound)
            return;

        UpdateHives();
        UpdateBurrowedSurge();
        UpdateInvincible();
    }
}
