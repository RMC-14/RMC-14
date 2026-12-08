using System.Linq;
using Content.Shared._RMC14.CCVar;
using Content.Shared._RMC14.Chemistry.Buildup;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Xenonids.Announce;
using Content.Shared._RMC14.Xenonids.Banish;
using Content.Shared._RMC14.Xenonids.Egg;
using Content.Shared._RMC14.Xenonids.Hive;
using Content.Shared._RMC14.Xenonids.IffTag;
using Content.Shared._RMC14.Xenonids.JoinXeno;
using Content.Shared._RMC14.Xenonids.Weeds;
using Content.Shared.Actions;
using Content.Shared.Administration.Logs;
using Content.Shared.Climbing.Components;
using Content.Shared.Climbing.Systems;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Follower;
using Content.Shared.Follower.Components;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Jittering;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Prototypes;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Network;
using Robust.Shared.Physics.Events;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Shared._RMC14.Xenonids.Evolution;

public sealed partial class XenoEvolutionSystem : EntitySystem
{
    [Dependency] private SharedActionsSystem _action = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private ClimbSystem _climb = default!;
    [Dependency] private IConfigurationManager _config = default!;
    [Dependency] private IComponentFactory _compFactory = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private EntityLookupSystem _entityLookup = default!;
    [Dependency] private FollowerSystem _follower = default!;
    [Dependency] private SharedGameTicker _gameTicker = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private SharedXenoAnnounceSystem _xenoAnnounce = default!;
    [Dependency] private SharedXenoHiveSystem _xenoHive = default!;
    [Dependency] private SharedXenoWeedsSystem _xenoWeeds = default!;
    [Dependency] private RMCXenoIffTagSystem _iffTag = default!;

    private TimeSpan _evolutionPointsRequireOvipositorAfter;
    private TimeSpan _evolutionAccumulatePointsBefore;
    private TimeSpan _evolveSameCasteCooldown;
    private TimeSpan _earlyEvoBoostBefore;
    private TimeSpan _queenRequirementGracePeriod;
    private const string RaffleGraceHealth = "rmc-xeno-evolution-raffle-grace-health";

    private readonly TimeSpan _raffleGracePeriod = TimeSpan.FromSeconds(30);
    private readonly TimeSpan _raffleHealingStall = TimeSpan.FromSeconds(5);
    private readonly TimeSpan _raffleResolveInterval = TimeSpan.FromSeconds(1);
    private TimeSpan _nextRaffleResolve;

    private readonly HashSet<EntityUid> _climbable = new();
    private readonly HashSet<EntityUid> _doors = new();
    private readonly HashSet<EntityUid> _intersecting = new();

    private EntityQuery<MobStateComponent> _mobStateQuery;

    public override void Initialize()
    {
        _mobStateQuery = GetEntityQuery<MobStateComponent>();

        SubscribeLocalEvent<MarinesLandedChangedEvent>(OnMarinesLandedChanged);
        SubscribeLocalEvent<HiveComponent, XenoHiveQueenChangedEvent>(OnHiveQueenChanged);

        SubscribeLocalEvent<XenoDevolveComponent, XenoOpenDevolveActionEvent>(OnXenoOpenDevolveAction);

        SubscribeLocalEvent<XenoEvolutionComponent, MapInitEvent>(OnXenoEvolveMapInit);
        SubscribeLocalEvent<XenoEvolutionComponent, XenoOpenEvolutionsActionEvent>(OnXenoEvolveAction);
        SubscribeLocalEvent<XenoEvolutionComponent, XenoEvolutionDoAfterEvent>(OnXenoEvolveDoAfter);
        SubscribeLocalEvent<XenoEvolutionComponent, NewXenoEvolvedEvent>(OnXenoEvolutionNewEvolved);
        SubscribeLocalEvent<XenoEvolutionComponent, XenoDevolvedEvent>(OnXenoEvolutionDevolved);

        SubscribeLocalEvent<XenoNewlyEvolvedComponent, PreventCollideEvent>(OnNewlyEvolvedPreventCollide);

        SubscribeLocalEvent<XenoEvolutionGranterComponent, NewXenoEvolvedEvent>(OnGranterEvolved);

        SubscribeLocalEvent<XenoOvipositorChangedEvent>(OnOvipositorChanged);

        SubscribeLocalEvent<XenoRaffleCandidateComponent, MobStateChangedEvent>(OnRaffleCandidateMobStateChanged);

        Subs.BuiEvents<XenoEvolutionComponent>(XenoEvolutionUIKey.Key,
            subs =>
            {
                subs.Event<XenoEvolveBuiMsg>(OnXenoEvolveBui);
                subs.Event<XenoStrainBuiMsg>(OnXenoStrainBui);
                subs.Event<XenoJoinRaffleBuiMsg>(OnXenoJoinRaffleBui);
                subs.Event<XenoLeaveRaffleBuiMsg>(OnXenoLeaveRaffleBui);
            });

        Subs.BuiEvents<XenoDevolveComponent>(XenoDevolveUIKey.Key,
            subs =>
            {
                subs.Event<XenoDevolveBuiMsg>(OnXenoDevolveBui);
            });

        Subs.CVar(_config, RMCCVars.RMCEvolutionPointsRequireOvipositorMinutes, v => _evolutionPointsRequireOvipositorAfter = TimeSpan.FromMinutes(v), true);
        Subs.CVar(_config, RMCCVars.RMCEvolutionPointsAccumulateBeforeMinutes, v => _evolutionAccumulatePointsBefore = TimeSpan.FromMinutes(v), true);
        Subs.CVar(_config, RMCCVars.RMCXenoEvolveSameCasteCooldownSeconds, v => _evolveSameCasteCooldown = TimeSpan.FromSeconds(v), true);
        Subs.CVar(_config, RMCCVars.RMCXenoEarlyEvoPointBoostBeforeMinutes, v => _earlyEvoBoostBefore = TimeSpan.FromMinutes(v), true);
        Subs.CVar(_config, RMCCVars.RMCXenoQueenRequirementGracePeriodMinutes, v => _queenRequirementGracePeriod = TimeSpan.FromMinutes(v), true);
    }

    private void OnXenoOpenDevolveAction(Entity<XenoDevolveComponent> xeno, ref XenoOpenDevolveActionEvent args)
    {
        if (args.Handled)
            return;

        if (!DamagedCheckPopup(xeno))
            return;

        if (!InterferenceCheckPopup(xeno))
            return;

        args.Handled = true;
        _ui.OpenUi(xeno.Owner, XenoDevolveUIKey.Key, xeno);
    }

    private void OnXenoEvolveMapInit(Entity<XenoEvolutionComponent> ent, ref MapInitEvent args)
    {
        _action.AddAction(ent, ref ent.Comp.Action, ent.Comp.ActionId);

        if (_net.IsClient)
            return;

        ent.Comp.MarinesLanded = MarinesHaveLanded();
    }

    private void OnXenoEvolveAction(Entity<XenoEvolutionComponent> xeno, ref XenoOpenEvolutionsActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _ui.OpenUi(xeno.Owner, XenoEvolutionUIKey.Key, xeno);

        _ui.SetUiState(xeno.Owner, XenoEvolutionUIKey.Key, BuildEvolveState(xeno.Owner));
    }

    private void OnXenoEvolveBui(Entity<XenoEvolutionComponent> xeno, ref XenoEvolveBuiMsg args)
    {
        var actor = args.Actor;
        _ui.CloseUi(xeno.Owner, XenoEvolutionUIKey.Key, actor);

        if (_net.IsClient)
            return;

        if (ShouldRaffle(xeno, args.Choice))
        {
            TryEnterRaffle(xeno, args.Choice);
            return;
        }

        if (!CanEvolvePopup(xeno, args.Choice))
        {
            Log.Warning($"{ToPrettyString(actor)} sent an invalid evolution choice: {args.Choice}.");
            return;
        }

        if (!DamagedCheckPopup(xeno, false))
            return;

        if (!InterferenceCheckPopup(xeno, false))
            return;

        var time = _timing.CurTime;
        if (_prototypes.TryIndex(args.Choice, out var choice) &&
            choice.HasComponent<XenoEvolutionGranterComponent>(_compFactory) &&
            _xenoHive.GetHive(xeno.Owner) is { } hive &&
            hive.Comp.LastQueenDeath is { } lastQueenDeath &&
            time < lastQueenDeath + hive.Comp.NewQueenCooldown)
        {
            var left = lastQueenDeath + hive.Comp.NewQueenCooldown - time;
            var msg = Loc.GetString("rmc-xeno-evolution-cant-evolve-recent-queen-death-minutes",
                ("minutes", left.Minutes),
                ("seconds", left.Seconds));
            if (left.Minutes == 0)
            {
                msg = Loc.GetString("rmc-xeno-evolution-cant-evolve-recent-queen-death-seconds",
                    ("seconds", left.Seconds));
            }

            _popup.PopupEntity(msg, xeno, xeno, PopupType.MediumCaution);
            return;
        }

        var ev = new XenoEvolutionDoAfterEvent(args.Choice);
        var doAfter = new DoAfterArgs(EntityManager, xeno, xeno.Comp.EvolutionDelay, ev, xeno)
        {
            BreakOnRest = false,
        };

        if (xeno.Comp.EvolutionDelay > TimeSpan.Zero)
            _popup.PopupClient(Loc.GetString("cm-xeno-evolution-start"), xeno, xeno);

        if (_doAfter.TryStartDoAfter(doAfter))
        {
            _jitter.DoJitter(xeno, xeno.Comp.EvolutionDelay, true, 80, 8, true);

            var popupOthers = Loc.GetString("rmc-xeno-evolution-start-others", ("xeno", xeno));
            _popup.PopupEntity(popupOthers, xeno, Filter.PvsExcept(xeno), true, PopupType.Medium);

            var popupSelf = Loc.GetString("rmc-xeno-evolution-start-self");
            _popup.PopupEntity(popupSelf, xeno, xeno, PopupType.Medium);
        }
    }

    private void OnXenoStrainBui(Entity<XenoEvolutionComponent> xeno, ref XenoStrainBuiMsg args)
    {
        var actor = args.Actor;
        _ui.CloseUi(xeno.Owner, XenoEvolutionUIKey.Key, actor);

        if (_net.IsClient)
            return;

        if (!xeno.Comp.Strains.Contains(args.Choice))
        {
            Log.Warning($"{ToPrettyString(actor)} sent an invalid strain choice: {args.Choice}.");
            return;
        }

        if (!BanishedCheckPopup(xeno, false))
            return;

        if (!ContainedCheckPopup(xeno))
            return;

        if (!DamagedCheckPopup(xeno, false))
            return;

        var newXeno = TransferXeno(xeno, args.Choice);
        var ev = new NewXenoEvolvedEvent(xeno, newXeno, false);
        RaiseLocalEvent(newXeno, ref ev, true);

        _adminLog.Add(LogType.RMCEvolve, $"Xenonid {ToPrettyString(xeno)} chose strain {ToPrettyString(newXeno)}");

        Del(xeno.Owner);

        var afterEv = new AfterNewXenoEvolvedEvent();
        RaiseLocalEvent(newXeno, ref afterEv);
    }

    private void OnXenoDevolveBui(Entity<XenoDevolveComponent> xeno, ref XenoDevolveBuiMsg args)
    {
        _ui.CloseUi(xeno.Owner, XenoEvolutionUIKey.Key, xeno);
        TryDevolve(xeno, args.Choice);
    }

    private void OnXenoEvolveDoAfter(Entity<XenoEvolutionComponent> xeno, ref XenoEvolutionDoAfterEvent args)
    {
        if (_net.IsClient || args.Handled)
            return;

        var valid = !args.Cancelled &&
                    _mind.TryGetMind(xeno, out _, out _) &&
                    CanEvolvePopup(xeno, args.Choice, ignoreEvolvesTo: args.IgnoreEvolvesTo);

        if (!valid)
        {
            if (TryComp(xeno, out XenoRaffleCandidateComponent? interrupted) && interrupted.Evolving)
            {
                interrupted.Evolving = false;
                Dirty(xeno, interrupted);
                if (_xenoHive.GetHive(xeno.Owner) is { } candHive)
                    RefreshRaffleUi(candHive);
            }

            return;
        }

        args.Handled = true;

        var wonRaffle = TryComp(xeno, out XenoRaffleCandidateComponent? won) && won.Target.Id == args.Choice.Id;

        var newXeno = TransferXeno(xeno, args.Choice);
        var ev = new NewXenoEvolvedEvent(xeno, newXeno, true);
        RaiseLocalEvent(newXeno, ref ev, true);

        _adminLog.Add(LogType.RMCEvolve, $"Xenonid {ToPrettyString(xeno)} evolved into {ToPrettyString(newXeno)}");

        Del(xeno.Owner);

        _popup.PopupEntity(Loc.GetString(wonRaffle ? "rmc-xeno-evolution-raffle-won" : "cm-xeno-evolution-end"), newXeno, newXeno);

        var afterEv = new AfterNewXenoEvolvedEvent();
        RaiseLocalEvent(newXeno, ref afterEv);
    }

    private void OnXenoEvolutionNewEvolved(Entity<XenoEvolutionComponent> xeno, ref NewXenoEvolvedEvent args)
    {
        TransferPoints((args.OldXeno, args.OldXeno), xeno, args.SubtractPoints);
        _jitter.DoJitter(xeno, xeno.Comp.EvolutionJitterDuration, true, 80, 8, true);
    }

    private void OnXenoEvolutionDevolved(Entity<XenoEvolutionComponent> xeno, ref XenoDevolvedEvent args)
    {
        TransferPoints(args.OldXeno, (xeno, xeno), false);
    }

    private void TransferPoints(Entity<XenoEvolutionComponent?> old, Entity<XenoEvolutionComponent> xeno, bool subtract)
    {
        if (!Resolve(old, ref old.Comp, false))
            return;

        xeno.Comp.Points = subtract ? FixedPoint2.Max(0, old.Comp.Points - old.Comp.Max) : old.Comp.Points;

        Dirty(xeno);
    }

    private void OnNewlyEvolvedPreventCollide(Entity<XenoNewlyEvolvedComponent> ent, ref PreventCollideEvent args)
    {
        if (ent.Comp.StopCollide.Contains(args.OtherEntity))
            args.Cancelled = true;
    }

    private void OnGranterEvolved(Entity<XenoEvolutionGranterComponent> ent, ref NewXenoEvolvedEvent args)
    {
        _xenoAnnounce.AnnounceSameHive(ent.Owner, Loc.GetString("rmc-new-queen"));
    }

    private void OnOvipositorChanged(ref XenoOvipositorChangedEvent ev)
    {
        if (_net.IsClient)
            return;

        var xenos = EntityQueryEnumerator<ActorComponent, XenoEvolutionComponent>();
        while (xenos.MoveNext(out var uid, out _, out _))
        {
            _ui.SetUiState(uid, XenoEvolutionUIKey.Key, BuildEvolveState(uid));
        }
    }

    private void OnMarinesLandedChanged(ref MarinesLandedChangedEvent ev)
    {
        if (_net.IsClient)
            return;

        var xenos = EntityQueryEnumerator<XenoEvolutionComponent>();
        while (xenos.MoveNext(out var uid, out var comp))
        {
            if (comp.MarinesLanded != ev.Landed)
            {
                comp.MarinesLanded = ev.Landed;
                Dirty(uid, comp);
            }

            if (HasComp<ActorComponent>(uid))
                _ui.SetUiState(uid, XenoEvolutionUIKey.Key, BuildEvolveState(uid));
        }
    }

    private void OnHiveQueenChanged(Entity<HiveComponent> ent, ref XenoHiveQueenChangedEvent ev)
    {
        if (_net.IsClient)
            return;

        var xenos = EntityQueryEnumerator<ActorComponent, XenoEvolutionComponent, HiveMemberComponent>();
        while (xenos.MoveNext(out var uid, out _, out _, out var member))
        {
            if (member.Hive == ent.Owner)
                _ui.SetUiState(uid, XenoEvolutionUIKey.Key, BuildEvolveState(uid));
        }
    }

    public bool ContainedCheckPopup(EntityUid xeno, bool doPopup = true)
    {
        if (!_container.IsEntityInContainer(xeno))
            return true;

        if (doPopup)
            _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-failed-bad-location"), xeno, xeno, PopupType.MediumCaution);

        return false;
    }

    public bool DamagedCheckPopup(EntityUid xeno, bool predicted = true, bool doPopup = true)
    {
        if (!TryComp(xeno, out DamageableComponent? damageable) ||
            damageable.TotalDamage <= 1)
            return true;

        if (predicted)
            _popup.PopupClient(Loc.GetString("rmc-xeno-evolution-cant-evolve-damaged"), xeno, xeno, PopupType.MediumCaution);
        else
            _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-cant-evolve-damaged"), xeno, xeno, PopupType.MediumCaution);

        return false;
    }

    private bool InterferenceCheckPopup(EntityUid xeno, bool predicted = true)
    {
        if (!HasComp<RMCHivemindInterferenceComponent>(xeno))
            return true;

        if (predicted)
            _popup.PopupClient(Loc.GetString("rmc-hivemind-interference-evolve"), xeno, xeno, PopupType.MediumCaution);
        else
            _popup.PopupEntity(Loc.GetString("rmc-hivemind-interference-evolve"), xeno, xeno, PopupType.MediumCaution);

        return false;
    }

    private bool BanishedCheckPopup(EntityUid xeno, bool predicted = true, bool doPopup = true)
    {
        if (!HasComp<XenoBanishComponent>(xeno))
            return true;

        if (!doPopup)
            return false;

        if (predicted)
            _popup.PopupClient(Loc.GetString("rmc-xeno-evolution-failed-banished"), xeno, xeno, PopupType.MediumCaution);
        else
            _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-failed-banished"), xeno, xeno, PopupType.MediumCaution);

        return false;
    }

    private bool CanEvolvePopup(Entity<XenoEvolutionComponent> xeno, EntProtoId newXeno, bool doPopup = true, bool ignoreEvolvesTo = false, List<XenoTierReservation>? reserved = null, bool ignoreFixable = false)
    {
        if (!BanishedCheckPopup(xeno, false, doPopup))
            return false;

        if (HasComp<XenoEvolutionLockedComponent>(xeno.Owner) ||
            _xenoHive.GetHive(xeno.Owner) is { Comp.EvolutionLocked: true } &&
            !(TryComp(xeno, out XenoComponent? xenoComp) && xenoComp.Tier == 0))
        {
            if (doPopup)
                _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-failed-locked"), xeno, xeno, PopupType.MediumCaution);

            return false;
        }

        var isEarlyEvo = xeno.Comp.EarlyEvolvesTo.Contains(newXeno);
        if (!ignoreEvolvesTo &&
            !xeno.Comp.EvolvesTo.Contains(newXeno) && !xeno.Comp.EvolvesToWithoutPoints.Contains(newXeno) && !isEarlyEvo)
            return false;

        if (!xeno.Comp.EvolvesToWithoutPoints.Contains(newXeno) && xeno.Comp.Points < xeno.Comp.Max)
        {
            if (doPopup)
                _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-failed-not-enough-points"), xeno, xeno, PopupType.MediumCaution);
            return false;
        }

        if (isEarlyEvo && xeno.Comp.MarinesLanded)
        {
            if (doPopup)
                _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-failed-marines-dropped"), xeno, xeno, PopupType.MediumCaution);
            return false;
        }

        if (!_prototypes.TryIndex(newXeno, out var prototype))
            return true;

        if (!ignoreFixable && !ContainedCheckPopup(xeno, doPopup))
            return false;

        if (prototype.HasComponent<XenoEvolutionGranterComponent>(_compFactory))
        {
            if (HiveHasLivingQueen(xeno.Owner))
            {
                if (doPopup)
                    _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-failed-queen-exists"), xeno, xeno, PopupType.MediumCaution);
                return false;
            }

            var queenEvolvableAt = _xenoHive.GetHive(xeno.Owner) is { } hive
                ? hive.Comp.NewQueenAt ?? _gameTicker.RoundStartTimeSpan
                : _gameTicker.RoundStartTimeSpan;

            var graceLeft = queenEvolvableAt + _queenRequirementGracePeriod - _timing.CurTime;
            if (graceLeft > TimeSpan.Zero)
            {
                var allowedEv = new XenoEvolveQueenAllowedEvent(xeno.Owner);
                RaiseLocalEvent(ref allowedEv);
                if (!allowedEv.Allowed)
                {
                    if (doPopup)
                    {
                        var msg = Loc.GetString("rmc-xeno-evolution-failed-queen-requirement-minutes",
                            ("minutes", graceLeft.Minutes),
                            ("seconds", graceLeft.Seconds));
                        if (graceLeft.Minutes == 0)
                        {
                            msg = Loc.GetString("rmc-xeno-evolution-failed-queen-requirement-seconds",
                                ("seconds", graceLeft.Seconds));
                        }

                        _popup.PopupEntity(msg, xeno, xeno, PopupType.MediumCaution);
                    }

                    return false;
                }
            }
        }

        if (prototype.HasComponent<XenoEvolutionGranterComponent>(_compFactory) &&
            _xenoHive.GetHive(xeno.Owner) is { Comp.AllowQueenEvolution: false })
        {
            if (doPopup)
                _popup.PopupEntity("We have no Queen to answer to anymore. We cannot evolve into one.", xeno, xeno, PopupType.MediumCaution);
            return false;
        }

        // TODO RMC14 revive jelly when added should not bring back dead queens
        if (prototype.TryComp(out XenoEvolutionCappedComponent? capped, _compFactory) &&
            HasLiving<XenoEvolutionCappedComponent>(capped.Max, e => e.Comp.Id == capped.Id && _xenoHive.FromSameHive(xeno.Owner, e.Owner)))
        {
            if (doPopup)
                _popup.PopupEntity(Loc.GetString("cm-xeno-evolution-failed-already-have", ("prototype", prototype.Name)), xeno, xeno, PopupType.MediumCaution);

            return false;
        }

        if (!xeno.Comp.CanEvolveWithoutGranter && !HiveHasGranter(xeno.Owner) && !HiveAllowsNoQueenEvolution(xeno.Owner))
        {
            if (doPopup)
            {
                _popup.PopupEntity(
                    Loc.GetString("cm-xeno-evolution-failed-hive-shaken"),
                    xeno,
                    xeno,
                    PopupType.MediumCaution
                );
            }

            return false;
        }


        if (!ignoreFixable && TryComp<RestrictEvolveOffWeedsComponent>(xeno.Owner, out var comp))
        {
            var coordinates = _transform.GetMoverCoordinates(xeno).SnapToGrid(EntityManager);
            if (_transform.GetGrid(coordinates) is not { } gridUid ||
                !TryComp(gridUid, out MapGridComponent? grid))
            {
                return false;
            }

            if (!_xenoWeeds.IsOnWeeds((gridUid, grid), coordinates) && comp.RestrictTime > _gameTicker.RoundDuration())
            {
                _popup.PopupEntity(
                    Loc.GetString("rmc-xeno-evolution-failed-early-weeds"),
                    xeno,
                    xeno,
                    PopupType.MediumCaution
                );
                return false;
            }
        }

        prototype.TryComp(out XenoComponent? newXenoComp, _compFactory);
        if (newXenoComp != null &&
            newXenoComp.UnlockAt > _gameTicker.RoundDuration())
        {
            if (doPopup)
            {
                _popup.PopupEntity(
                    Loc.GetString("cm-xeno-evolution-failed-cannot-support"),
                    xeno,
                    xeno,
                    PopupType.MediumCaution
                );
            }

            return false;
        }

        if (newXenoComp != null &&
            !newXenoComp.BypassTierCount &&
            _xenoHive.GetHive(xeno.Owner) is { } oldHive &&
            !HasTierRoom(oldHive, newXeno, newXenoComp.Tier, reserved))
        {
            if (doPopup)
            {
                _popup.PopupEntity(
                    Loc.GetString("cm-xeno-evolution-failed-hive-full", ("tier", newXenoComp.Tier)),
                    xeno,
                    xeno,
                    PopupType.MediumCaution
                );
            }

            return false;
        }

        if (TryComp(xeno, out XenoRecentlyDevolvedComponent? recently) &&
            recently.Recent.TryGetValue(newXeno, out var at) &&
            at + _evolveSameCasteCooldown > _timing.CurTime)
        {
            var timeRemaining = at + _evolveSameCasteCooldown - _timing.CurTime;
            var msg = Loc.GetString("rmc-xeno-evolution-cant-evolve-caste-cooldown",
                ("minutes", timeRemaining.Minutes),
                ("seconds", timeRemaining.Seconds));

            if (doPopup)
                _popup.PopupEntity(msg, xeno, xeno, PopupType.MediumCaution);

            return false;
        }

        return true;
    }

    private bool CanEvolveAny(Entity<XenoEvolutionComponent> xeno)
    {
        if (xeno.Comp.Points >= xeno.Comp.Max &&
            (xeno.Comp.EvolvesTo.Count > 0 || (!xeno.Comp.MarinesLanded && xeno.Comp.EarlyEvolvesTo.Count > 0)))
            return true;

        foreach (var evolution in xeno.Comp.EvolvesToWithoutPoints)
        {
            if (CanEvolvePopup(xeno, evolution, false))
                return true;
        }

        return false;
    }

    public bool HasTierRoom(Entity<HiveComponent> hive, EntProtoId newXeno, int tier, List<XenoTierReservation>? reserved = null)
    {
        if (!_xenoHive.TryGetTierLimit((hive, hive.Comp), tier, out var limit))
            return true;

        var existing = 0;
        var total = hive.Comp.BurrowedLarva;

        var current = EntityQueryEnumerator<XenoComponent, HiveMemberComponent>();
        var slotCount = hive.Comp.FreeSlots.ToDictionary();
        while (current.MoveNext(out var uid, out var existingComp, out var member))
        {
            if (_mobState.IsDead(uid))
                continue;

            if (member.Hive != hive.Owner || !existingComp.CountedInSlots)
                continue;

            total++;

            if (existingComp.Tier < tier)
                continue;

            if (slotCount.ContainsKey(existingComp.Role.Id) && slotCount[existingComp.Role.Id] > 0)
                slotCount[existingComp.Role.Id] -= 1;
            else
                existing++;
        }

        if (reserved != null)
        {
            foreach (var reservation in reserved)
            {
                if (reservation.Tier < tier || reservation.FromTier >= tier)
                    continue;

                if (slotCount.TryGetValue(reservation.Target, out var free) && free > 0)
                    slotCount[reservation.Target] = free - 1;
                else
                    existing++;
            }
        }

        if (total != 0 && existing / (float) total >= limit && (!slotCount.ContainsKey(newXeno) || slotCount[newXeno] <= 0))
            return false;

        return true;
    }

    private XenoHiveRaffleComponent EnsureHiveRaffle(EntityUid hive)
    {
        if (_net.IsClient)
            return CompOrNull<XenoHiveRaffleComponent>(hive) ?? new XenoHiveRaffleComponent();

        return EnsureComp<XenoHiveRaffleComponent>(hive);
    }

    private void OnRaffleCandidateMobStateChanged(Entity<XenoRaffleCandidateComponent> ent, ref MobStateChangedEvent args)
    {
        if (_net.IsClient || args.NewMobState != MobState.Dead)
            return;

        LeaveRaffle(ent.Owner);
    }

    private void OnXenoJoinRaffleBui(Entity<XenoEvolutionComponent> xeno, ref XenoJoinRaffleBuiMsg args)
    {
        if (_net.IsClient)
            return;

        TryEnterRaffle(xeno, args.Choice);
    }

    private bool TryEnterRaffle(Entity<XenoEvolutionComponent> xeno, EntProtoId target)
    {
        if (!_prototypes.TryIndex(target, out var proto) ||
            !proto.TryComp(out XenoComponent? targetXeno, _compFactory))
        {
            return false;
        }

        if (_xenoHive.GetHive(xeno.Owner) is not { } hive)
            return false;

        var raffle = EnsureHiveRaffle(hive);
        if (!CanRaffleFor(xeno, raffle, target, targetXeno.Tier, out var leapfrog))
            return false;

        var cand = EnsureComp<XenoRaffleCandidateComponent>(xeno);
        cand.Target = target;
        cand.Tier = targetXeno.Tier;
        cand.Leapfrog = leapfrog;

        cand.RaffleCost = leapfrog ? ComputeLeapfrogCost(xeno, target) : FixedPoint2.Zero;
        cand.RaffleProgress = FixedPoint2.Min(xeno.Comp.Points, cand.RaffleCost);

        Dirty(xeno, cand);

        _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-raffle-entered", ("caste", proto.Name)), xeno, xeno);
        RefreshRaffleUi(hive);
        return true;
    }

    private bool CanRaffleFor(Entity<XenoEvolutionComponent> xeno, XenoHiveRaffleComponent raffle, EntProtoId target, int targetTier, out bool leapfrog)
    {
        leapfrog = false;
        if (!raffle.RaffleTiers.TryGetValue(targetTier, out var phaseAEnabled))
            return false;

        if (xeno.Comp.EvolvesTo.Contains(target) ||
            xeno.Comp.EarlyEvolvesTo.Contains(target) ||
            xeno.Comp.EvolvesToWithoutPoints.Contains(target))
        {
            return true;
        }

        var phaseAOpen = phaseAEnabled && !raffle.PhaseAClosedTiers.Contains(targetTier);
        var currentTier = CompOrNull<XenoComponent>(xeno)?.Tier ?? 0;
        if (!phaseAOpen || currentTier >= targetTier || !IsInEvolutionLine(xeno, target))
            return false;

        leapfrog = true;
        return true;
    }

    private bool TryCarryRaffleEntry(EntityUid oldXeno, XenoRaffleCandidateComponent old, EntityUid newXeno)
    {
        if (!TryComp(newXeno, out XenoEvolutionComponent? evolution) ||
            _xenoHive.GetHive(newXeno) is not { } hive)
        {
            return false;
        }

        var xeno = new Entity<XenoEvolutionComponent>(newXeno, evolution);
        if (!CanRaffleFor(xeno, EnsureHiveRaffle(hive), old.Target, old.Tier, out var leapfrog))
            return false;

        var cand = EnsureComp<XenoRaffleCandidateComponent>(newXeno);
        cand.Target = old.Target;
        cand.Tier = old.Tier;
        cand.Leapfrog = leapfrog;
        cand.RaffleCost = leapfrog ? ComputeLeapfrogCost(xeno, old.Target) : FixedPoint2.Zero;

        var progress = old.Leapfrog
            ? old.RaffleProgress - FixedPoint2.Max(FixedPoint2.Zero, old.RaffleCost - cand.RaffleCost)
            : CompOrNull<XenoEvolutionComponent>(oldXeno)?.Points ?? FixedPoint2.Zero;
        cand.RaffleProgress = FixedPoint2.Clamp(progress, FixedPoint2.Zero, cand.RaffleCost);
        Dirty(newXeno, cand);
        return true;
    }

    private bool ShouldRaffle(Entity<XenoEvolutionComponent> xeno, EntProtoId target)
    {
        if (!_prototypes.TryIndex(target, out var proto) ||
            !proto.TryComp(out XenoComponent? targetXeno, _compFactory) ||
            _xenoHive.GetHive(xeno.Owner) is not { } hive)
        {
            return false;
        }

        var raffle = EnsureHiveRaffle(hive);
        if (!raffle.RaffleTiers.TryGetValue(targetXeno.Tier, out var phaseAEnabled))
            return false;

        if (phaseAEnabled && !raffle.PhaseAClosedTiers.Contains(targetXeno.Tier))
            return true;

        if (targetXeno.BypassTierCount)
            return false;

        return HasRaffleQueue(hive, targetXeno.Tier, xeno) || !HasTierRoom(hive, target, targetXeno.Tier);
    }

    private bool HasRaffleQueue(EntityUid hive, int tier, EntityUid except)
    {
        var query = EntityQueryEnumerator<XenoRaffleCandidateComponent, HiveMemberComponent>();
        while (query.MoveNext(out var uid, out var cand, out var member))
        {
            if (uid != except && member.Hive == hive && cand.Tier == tier)
                return true;
        }

        return false;
    }

    private void OnXenoLeaveRaffleBui(Entity<XenoEvolutionComponent> xeno, ref XenoLeaveRaffleBuiMsg args)
    {
        if (_net.IsClient)
            return;

        LeaveRaffle(xeno.Owner);
    }

    private void LeaveRaffle(EntityUid xeno)
    {
        if (!RemComp<XenoRaffleCandidateComponent>(xeno))
            return;

        if (_xenoHive.GetHive(xeno) is { } hive)
            RefreshRaffleUi(hive);
    }

    private bool IsInEvolutionLine(Entity<XenoEvolutionComponent> xeno, EntProtoId target)
    {
        var early = !xeno.Comp.MarinesLanded;
        var visited = new HashSet<string>();
        var pending = new Queue<EntProtoId>();

        void Enqueue(XenoEvolutionComponent evolution)
        {
            foreach (var next in evolution.EvolvesTo)
                pending.Enqueue(next);

            if (!early)
                return;

            foreach (var next in evolution.EarlyEvolvesTo)
                pending.Enqueue(next);
        }

        Enqueue(xeno.Comp);
        while (pending.TryDequeue(out var current))
        {
            if (current.Id == target.Id)
                return true;

            if (!visited.Add(current.Id))
                continue;

            if (_prototypes.TryIndex(current, out var proto) &&
                proto.TryComp(out XenoEvolutionComponent? evolution, _compFactory))
            {
                Enqueue(evolution);
            }
        }

        return false;
    }

    private FixedPoint2 ComputeLeapfrogCost(Entity<XenoEvolutionComponent> xeno, EntProtoId target)
    {
        var cost = xeno.Comp.Max;
        var currentTier = CompOrNull<XenoComponent>(xeno)?.Tier ?? 0;
        var visited = new HashSet<string>();
        var current = target;
        while (visited.Add(current.Id) &&
               _prototypes.TryIndex(current, out var proto) &&
               proto.TryComp(out XenoDevolveComponent? devolve, _compFactory) &&
               devolve.DevolvesTo.Length > 0)
        {
            var next = devolve.DevolvesTo[0];
            if (!_prototypes.TryIndex(next, out var nextProto) ||
                !nextProto.TryComp(out XenoComponent? nextXeno, _compFactory) ||
                nextXeno.Tier <= currentTier)
            {
                break;
            }

            if (nextProto.TryComp(out XenoEvolutionComponent? nextEvo, _compFactory))
                cost += nextEvo.Max;

            current = next;
        }

        return cost;
    }

    private void ResolveRaffles()
    {
        var byHive = new Dictionary<EntityUid, List<Entity<XenoRaffleCandidateComponent>>>();

        var query = EntityQueryEnumerator<XenoRaffleCandidateComponent>();
        while (query.MoveNext(out var uid, out var cand))
        {
            if (_mobState.IsDead(uid) ||
                _xenoHive.GetHive(uid) is not { } candHive)
            {
                LeaveRaffle(uid);
                continue;
            }

            byHive.GetOrNew(candHive.Owner).Add((uid, cand));
        }

        foreach (var (hiveUid, candidates) in byHive)
        {
            if (!TryComp(hiveUid, out HiveComponent? hiveComp))
                continue;

            var hive = new Entity<HiveComponent>(hiveUid, hiveComp);
            var raffle = EnsureHiveRaffle(hiveUid);
            var changed = false;

            _random.Shuffle(candidates);
            candidates.Sort((a, b) => GetRafflePriority(a.Comp).CompareTo(GetRafflePriority(b.Comp)));

            var reserved = new List<XenoTierReservation>();
            var wonTiers = new HashSet<int>();
            var assignedTiers = new HashSet<int>();

            foreach (var cand in candidates)
            {
                var wasEvolving = cand.Comp.Evolving;
                var hadGrace = cand.Comp.GraceUntil != null;
                if (TryResolveCandidate(cand, reserved))
                    changed = true;

                if (!wasEvolving && cand.Comp.Evolving)
                {
                    wonTiers.Add(cand.Comp.Tier);
                    assignedTiers.Add(cand.Comp.Tier);
                }
                else if (!hadGrace && cand.Comp.GraceUntil != null)
                {
                    assignedTiers.Add(cand.Comp.Tier);
                }
            }

            foreach (var tier in assignedTiers)
            {
                if (raffle.RaffleTiers.ContainsKey(tier) && raffle.PhaseAClosedTiers.Add(tier))
                {
                    Dirty(hiveUid, raffle);
                    changed = true;
                }
            }

            foreach (var cand in candidates)
            {
                if (cand.Comp.Evolving || !HasComp<XenoRaffleCandidateComponent>(cand))
                    continue;

                if (cand.Comp.Leapfrog &&
                    cand.Comp.GraceUntil == null &&
                    raffle.PhaseAClosedTiers.Contains(cand.Comp.Tier))
                {
                    _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-raffle-left-closed"), cand.Owner, cand.Owner, PopupType.MediumCaution);
                    RemComp<XenoRaffleCandidateComponent>(cand);
                    changed = true;
                    continue;
                }

                if (cand.Comp.Skipped && wonTiers.Contains(cand.Comp.Tier))
                {
                    cand.Comp.Skipped = false;
                    Dirty(cand);
                }
            }

            if (changed)
                RefreshRaffleUi(hive);
        }
    }

    private static int GetRafflePriority(XenoRaffleCandidateComponent cand)
    {
        if (cand.Evolving || cand.GraceUntil != null)
            return 0;

        return cand.Skipped ? 2 : 1;
    }

    private bool TryResolveCandidate(
        Entity<XenoRaffleCandidateComponent> cand,
        List<XenoTierReservation> reserved)
    {
        if (!TryComp(cand.Owner, out XenoEvolutionComponent? evo))
            return false;

        var tier = cand.Comp.Tier;
        var reservation = new XenoTierReservation(cand.Comp.Target, tier, CompOrNull<XenoComponent>(cand)?.Tier ?? 0);

        if (cand.Comp.Evolving)
        {
            reserved.Add(reservation);
            return false;
        }

        if (cand.Comp.Leapfrog && !IsInEvolutionLine((cand.Owner, evo), cand.Comp.Target))
        {
            _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-raffle-out-of-line"), cand.Owner, cand.Owner, PopupType.MediumCaution);
            RemComp<XenoRaffleCandidateComponent>(cand);
            return true;
        }

        if (!CanEvolvePopup((cand.Owner, evo), cand.Comp.Target, false, ignoreEvolvesTo: cand.Comp.Leapfrog, reserved: reserved, ignoreFixable: true))
        {
            return ClearGraceIfHeld(cand);
        }

        if (cand.Comp.Leapfrog && cand.Comp.RaffleProgress < cand.Comp.RaffleCost)
            return ClearGraceIfHeld(cand);

        if (GetUnmetGraceRequirement((cand.Owner, evo)) is { } reason)
        {
            if (cand.Comp.Skipped)
                return false;

            var now = _timing.CurTime;
            if (cand.Comp.GraceUntil is { } until)
            {
                var healing = reason == RaffleGraceHealth && UpdateGraceHealing(cand, now);
                if (now < until || healing)
                {
                    reserved.Add(reservation);
                    return false;
                }

                _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-raffle-missed"), cand.Owner, cand.Owner, PopupType.MediumCaution);
                cand.Comp.GraceUntil = null;
                cand.Comp.Skipped = true;
                Dirty(cand);
                return true;
            }

            cand.Comp.GraceUntil = now + _raffleGracePeriod;
            cand.Comp.GraceDamage = CompOrNull<DamageableComponent>(cand)?.TotalDamage ?? FixedPoint2.Zero;
            cand.Comp.GraceHealedAt = null;
            Dirty(cand);
            reserved.Add(reservation);
            _popup.PopupEntity(
                Loc.GetString(reason, ("seconds", (int)_raffleGracePeriod.TotalSeconds)),
                cand.Owner,
                cand.Owner,
                PopupType.LargeCaution);
            return true;
        }

        if (!StartRaffleEvolve(cand, (cand.Owner, evo)))
            return false;

        reserved.Add(reservation);
        return true;
    }

    private bool StartRaffleEvolve(Entity<XenoRaffleCandidateComponent> cand, Entity<XenoEvolutionComponent> evo)
    {
        var ev = new XenoEvolutionDoAfterEvent(cand.Comp.Target)
        {
            IgnoreEvolvesTo = cand.Comp.Leapfrog,
        };
        var doAfter = new DoAfterArgs(EntityManager, cand.Owner, evo.Comp.EvolutionDelay, ev, cand.Owner)
        {
            BreakOnRest = false,
        };

        if (!_doAfter.TryStartDoAfter(doAfter))
            return false;

        cand.Comp.Evolving = true;
        cand.Comp.GraceUntil = null;
        Dirty(cand);

        _jitter.DoJitter(cand.Owner, evo.Comp.EvolutionDelay, true, 80, 8, true);
        _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-start-others", ("xeno", cand.Owner)), cand.Owner, Filter.PvsExcept(cand.Owner), true, PopupType.Medium);
        _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-start-self"), cand.Owner, cand.Owner, PopupType.Medium);
        _audio.PlayGlobal(evo.Comp.RaffleWonSound, cand.Owner);
        return true;
    }

    private bool ClearGraceIfHeld(Entity<XenoRaffleCandidateComponent> cand)
    {
        if (cand.Comp.GraceUntil == null)
            return false;

        cand.Comp.GraceUntil = null;
        Dirty(cand);
        return true;
    }

    private bool UpdateGraceHealing(Entity<XenoRaffleCandidateComponent> cand, TimeSpan now)
    {
        var damage = CompOrNull<DamageableComponent>(cand)?.TotalDamage ?? FixedPoint2.Zero;
        if (damage < cand.Comp.GraceDamage)
        {
            cand.Comp.GraceDamage = damage;
            cand.Comp.GraceHealedAt = now;
            return true;
        }

        if (damage > cand.Comp.GraceDamage)
        {
            cand.Comp.GraceDamage = damage;
            return false;
        }

        return cand.Comp.GraceHealedAt is { } healedAt && now < healedAt + _raffleHealingStall;
    }

    private string? GetUnmetGraceRequirement(Entity<XenoEvolutionComponent> xeno)
    {
        if (TryComp(xeno, out DamageableComponent? damageable) && damageable.TotalDamage > 1)
            return RaffleGraceHealth;

        if (_container.IsEntityInContainer(xeno))
            return "rmc-xeno-evolution-raffle-grace-location";

        if (TryComp<RestrictEvolveOffWeedsComponent>(xeno.Owner, out var restrict))
        {
            var coordinates = _transform.GetMoverCoordinates(xeno.Owner).SnapToGrid(EntityManager);
            if (_transform.GetGrid(coordinates) is not { } gridUid ||
                !TryComp(gridUid, out MapGridComponent? grid))
            {
                return "rmc-xeno-evolution-raffle-grace-weeds";
            }

            if (!_xenoWeeds.IsOnWeeds((gridUid, grid), coordinates) && restrict.RestrictTime > _gameTicker.RoundDuration())
                return "rmc-xeno-evolution-raffle-grace-weeds";
        }

        return null;
    }

    private XenoEvolveBuiState BuildEvolveState(EntityUid xeno)
    {
        var candidates = new Dictionary<string, int>();
        var raffleGated = new HashSet<string>();
        var leapfrogTargets = new List<string>();
        var phaseAActive = false;

        if (_xenoHive.GetHive(xeno) is { } hive &&
            TryComp(xeno, out XenoEvolutionComponent? evoComp))
        {
            var xenoEnt = new Entity<XenoEvolutionComponent>(xeno, evoComp);
            var raffle = EnsureHiveRaffle(hive);
            var currentTier = CompOrNull<XenoComponent>(xeno)?.Tier ?? 0;

            foreach (var target in evoComp.EvolvesTo)
            {
                if (ShouldRaffle(xenoEnt, target))
                    raffleGated.Add(target.Id);
            }

            foreach (var target in evoComp.EarlyEvolvesTo)
            {
                if (ShouldRaffle(xenoEnt, target))
                    raffleGated.Add(target.Id);
            }

            foreach (var (tier, phaseAEnabled) in raffle.RaffleTiers)
            {
                var phaseAOpen = phaseAEnabled && !raffle.PhaseAClosedTiers.Contains(tier);
                if (!phaseAOpen)
                    continue;

                phaseAActive = true;

                if (currentTier < tier &&
                    raffle.LeapfrogTargets.TryGetValue(tier, out var targets))
                {
                    foreach (var target in targets)
                    {
                        if (IsInEvolutionLine(xenoEnt, target))
                            leapfrogTargets.Add(target.Id);
                    }
                }
            }

            var query = EntityQueryEnumerator<XenoRaffleCandidateComponent, HiveMemberComponent>();
            while (query.MoveNext(out _, out var cand, out var member))
            {
                if (member.Hive != hive.Owner)
                    continue;

                candidates[cand.Target.Id] = candidates.GetValueOrDefault(cand.Target.Id) + 1;
            }
        }

        return new XenoEvolveBuiState(LackingOvipositor(xeno), candidates, raffleGated, leapfrogTargets, phaseAActive);
    }

    private void RefreshRaffleUi(Entity<HiveComponent> hive)
    {
        if (_net.IsClient)
            return;

        var xenos = EntityQueryEnumerator<ActorComponent, XenoEvolutionComponent, HiveMemberComponent>();
        while (xenos.MoveNext(out var uid, out _, out _, out var member))
        {
            if (member.Hive == hive.Owner)
                _ui.SetUiState(uid, XenoEvolutionUIKey.Key, BuildEvolveState(uid));
        }
    }

    // TODO RMC14 make this a property of the hive component
    // TODO RMC14 per-hive
    public int GetLiving<T>(Predicate<Entity<T>>? predicate = null) where T : IComponent
    {
        var total = 0;
        var query = EntityQueryEnumerator<T>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (_mobStateQuery.TryComp(uid, out var mobState) &&
                _mobState.IsDead(uid, mobState))
            {
                continue;
            }

            if (predicate != null && !predicate((uid, comp)))
                continue;

            total++;
        }

        return total;
    }

    // TODO RMC14 make this a property of the hive component
    // TODO RMC14 per-hive
    public bool HasLiving<T>(int count, Predicate<Entity<T>>? predicate = null) where T : IComponent
    {
        if (count <= 0)
            return true;

        var total = 0;
        var query = EntityQueryEnumerator<T>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (_mobStateQuery.TryComp(uid, out var mobState) &&
                _mobState.IsDead(uid, mobState))
            {
                continue;
            }

            if (predicate != null && !predicate((uid, comp)))
                continue;

            total++;

            if (total >= count)
                return true;
        }

        return false;
    }

    public FixedPoint2 AddPointsCapped(Entity<XenoEvolutionComponent?> evolution, FixedPoint2 points)
    {
        if (!Resolve(evolution, ref evolution.Comp, false))
            return FixedPoint2.Zero;

        var oldPoints = evolution.Comp.Points;
        evolution.Comp.Points += FixedPoint2.Min(evolution.Comp.Max, points);
        Dirty(evolution);

        return evolution.Comp.Points - oldPoints;
    }

    public void SetPoints(Entity<XenoEvolutionComponent> evolution, FixedPoint2 points)
    {
        evolution.Comp.Points = points;
        Dirty(evolution);
    }

    public bool NeedsOvipositor()
    {
        return _gameTicker.RoundDuration() > _evolutionPointsRequireOvipositorAfter;
    }

    public bool HasOvipositor()
    {
        return HasLiving<XenoEvolutionGranterComponent>(1, e => HasComp<XenoAttachedOvipositorComponent>(e));
    }

    public bool HasOvipositor(EntityUid hive)
    {
        return HasLiving<XenoEvolutionGranterComponent>(1,
            e => HasComp<XenoAttachedOvipositorComponent>(e) && _xenoHive.IsMember(e.Owner, hive));
    }

    public bool LackingOvipositor(EntityUid xeno)
    {
        return NeedsOvipositor() && !HiveAllowsNoQueenEvolution(xeno) && !HiveHasOvipositor(xeno);
    }

    private bool MarinesHaveLanded()
    {
        var query = EntityQueryEnumerator<ActiveGameRuleComponent, CMDistressSignalRuleComponent>();
        while (query.MoveNext(out _, out var distress))
        {
            return distress.MarinesLanded;
        }

        return false;
    }

    private bool HiveHasGranter(EntityUid xeno)
    {
        if (_xenoHive.GetHive(xeno) is not { } hive)
            return false;

        return HasLiving<XenoEvolutionGranterComponent>(1, e => _xenoHive.IsMember(e.Owner, hive.Owner));
    }

    private bool HiveHasOvipositor(EntityUid xeno)
    {
        return _xenoHive.GetHive(xeno) is { } hive && HasOvipositor(hive.Owner);
    }

    private bool HiveAllowsNoQueenEvolution(EntityUid xeno)
    {
        return _xenoHive.GetHive(xeno) is { } hive && hive.Comp.AllowNoQueenEvolution;
    }

    private bool HiveHasLivingQueen(EntityUid xeno)
    {
        if (_xenoHive.GetHive(xeno) is not { } hive)
            return false;

        var queen = hive.Comp.CurrentQueen;
        if (queen == null || TerminatingOrDeleted(queen.Value))
            return false;

        return !_mobState.IsDead(queen.Value);
    }

    private EntityUid TransferXeno(EntityUid xeno, EntProtoId proto)
    {
        var coordinates = _transform.GetMoverCoordinates(xeno);
        var newXeno = SpawnAttachedTo(proto, coordinates);
        _xenoHive.SetSameHive(xeno, newXeno);

        RemComp<CanBeLarvaQueuedComponent>(xeno);

        if (_mind.TryGetMind(xeno, out var mindId, out _))
        {
            _mind.TransferTo(mindId, newXeno);
            _mind.UnVisit(mindId);
        }

        if (TryComp(xeno, out XenoRaffleCandidateComponent? candidate))
        {
            if (candidate.Target.Id != proto.Id && !TryCarryRaffleEntry(xeno, candidate, newXeno))
                _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-raffle-left-changed"), newXeno, newXeno, PopupType.MediumCaution);

            LeaveRaffle(xeno);
        }

        foreach (var held in _hands.EnumerateHeld(xeno))
        {
            _hands.TryDrop(xeno, held);
        }

        // TODO RMC14 this is a hack because climbing on a newly created entity does not work properly for the client
        var comp = EnsureComp<XenoNewlyEvolvedComponent>(newXeno);

        _doors.Clear();
        _entityLookup.GetEntitiesIntersecting(xeno, _doors);
        foreach (var id in _doors)
        {
            if (HasComp<DoorComponent>(id) || HasComp<AirlockComponent>(id))
                comp.StopCollide.Add(id);
        }

        var newRecently = EnsureComp<XenoRecentlyDevolvedComponent>(newXeno);
        if (TryComp(xeno, out XenoRecentlyDevolvedComponent? oldRecently))
        {
            foreach (var (id, time) in oldRecently.Recent)
            {
                newRecently.Recent[id] = time;
            }
        }

        if (Prototype(xeno)?.ID is { } oldId)
            newRecently.Recent[oldId] = _timing.CurTime;

        _iffTag.TransferTag(xeno, newXeno);
        var followers = EntityQueryEnumerator<FollowerComponent>();
        while (followers.MoveNext(out var uid, out var follower))
        {
            if (follower.Following == xeno)
            {
                _follower.StartFollowingEntity(uid, newXeno);
            }
        }

        return newXeno;
    }

    private void TryDevolve(Entity<XenoDevolveComponent> xeno, EntProtoId to, bool damagedCheck = true)
    {
        if (!BanishedCheckPopup(xeno))
            return;

        if (HasComp<XenoEvolutionLockedComponent>(xeno) ||
            _xenoHive.GetHive(xeno.Owner) is { Comp.EvolutionLocked: true })
        {
            _popup.PopupClient(Loc.GetString("rmc-xeno-evolution-failed-locked"), xeno, xeno, PopupType.MediumCaution);
            return;
        }

        if (damagedCheck && !DamagedCheckPopup(xeno))
            return;

        if (!InterferenceCheckPopup(xeno))
            return;

        if (Devolve(xeno, to) is { } newXeno && _net.IsServer)
            _popup.PopupEntity(Loc.GetString("rmc-xeno-evolution-devolve", ("xeno", newXeno)), newXeno, newXeno, PopupType.LargeCaution);
    }

    public EntityUid? Devolve(Entity<XenoDevolveComponent> xeno, EntProtoId to)
    {
        if (_net.IsClient ||
            !xeno.Comp.DevolvesTo.Contains(to))
        {
            return null;
        }

        return DevolveInto(xeno, to);
    }

    /// Devolves a xeno into any prototype, without checking its <see cref="XenoDevolveComponent.DevolvesTo"/>.
    public EntityUid DevolveInto(EntityUid xeno, EntProtoId to)
    {
        var newXeno = TransferXeno(xeno, to);
        var ev = new XenoDevolvedEvent(xeno, newXeno);
        RaiseLocalEvent(newXeno, ref ev, true);

        _adminLog.Add(LogType.RMCDevolve, $"Xenonid {ToPrettyString(xeno)} devolved into {ToPrettyString(newXeno)}");

        Del(xeno);

        var afterEv = new AfterNewXenoEvolvedEvent();
        RaiseLocalEvent(newXeno, ref afterEv);

        return newXeno;
    }

    public override void Update(float frameTime)
    {
        var newly = EntityQueryEnumerator<XenoNewlyEvolvedComponent>();
        while (newly.MoveNext(out var uid, out var comp))
        {
            if (comp.TriedClimb)
            {
                _intersecting.Clear();
                _entityLookup.GetEntitiesIntersecting(uid, _intersecting);
                for (var i = comp.StopCollide.Count - 1; i >= 0; i--)
                {
                    var colliding = comp.StopCollide[i];
                    if (!_intersecting.Contains(colliding))
                        comp.StopCollide.RemoveAt(i);
                }

                if (comp.StopCollide.Count == 0)
                    RemCompDeferred<XenoNewlyEvolvedComponent>(uid);

                continue;
            }

            comp.TriedClimb = true;
            if (TryComp(uid, out ClimbingComponent? climbing))
            {
                _climbable.Clear();
                _entityLookup.GetEntitiesIntersecting(uid, _climbable);

                foreach (var intersecting in _climbable)
                {
                    if (HasComp<ClimbableComponent>(intersecting))
                    {
                        _climb.ForciblySetClimbing(uid, intersecting);
                        Dirty(uid, climbing);
                        break;
                    }
                }
            }
        }

        if (_net.IsClient)
            return;

        var time = _timing.CurTime;
        var roundDuration = _gameTicker.RoundDuration();
        var needsOvipositor = NeedsOvipositor();
        if (needsOvipositor)
        {
            var granters = EntityQueryEnumerator<XenoEvolutionGranterComponent>();
            while (granters.MoveNext(out var uid, out var granter))
            {
                if (granter.GotOvipositorPopup)
                    continue;

                granter.GotOvipositorPopup = true;
                Dirty(uid, granter);

                _popup.PopupEntity("It is time to settle down and let your children grow.",
                    uid,
                    uid,
                    PopupType.LargeCaution
                );

                _xenoHive.AnnounceNeedsOvipositorToSameHive(uid);
            }
        }

        var evoBonus = FixedPoint2.Zero;
        var bonuses = EntityQueryEnumerator<EvolutionBonusComponent>();
        while (bonuses.MoveNext(out var comp))
        {
            evoBonus += comp.Amount;
        }

        FixedPoint2? evoOverride = null;
        var overrides = EntityQueryEnumerator<EvolutionOverrideComponent>();
        while (overrides.MoveNext(out var comp))
        {
            evoOverride = comp.Amount;
        }

        var evolution = EntityQueryEnumerator<XenoEvolutionComponent>();
        while (evolution.MoveNext(out var uid, out var comp))
        {
            if (comp.Max == FixedPoint2.Zero)
                continue;

            if (time < comp.LastPointsAt + TimeSpan.FromSeconds(1))
                continue;

            comp.LastPointsAt = time;
            Dirty(uid, comp);

            if (!comp.GotPopup && CanEvolveAny((uid, comp)))
            {
                comp.GotPopup = true;
                Dirty(uid, comp);

                _popup.PopupEntity(Loc.GetString("cm-xeno-evolution-ready"), uid, uid, PopupType.Large);
                _audio.PlayEntity(comp.EvolutionReadySound, uid, uid);
                continue;
            }
            var hive = _xenoHive.GetHive(uid);
            var points = hive?.Comp.EvolutionPointsPerSecond ??
                         (_earlyEvoBoostBefore > _gameTicker.RoundDuration() ? comp.EarlyPointsPerSecond : comp.PointsPerSecond);
            var gain = evoOverride ?? points + evoBonus;
            var lacksGranter = needsOvipositor &&
                               comp.RequiresGranter &&
                               hive?.Comp.AllowNoQueenEvolution != true &&
                               !HiveHasOvipositor(uid);

            if (TryComp(uid, out XenoRaffleCandidateComponent? raffleCand) &&
                raffleCand.Leapfrog &&
                raffleCand.RaffleProgress < raffleCand.RaffleCost &&
                !lacksGranter)
            {
                raffleCand.RaffleProgress = FixedPoint2.Min(raffleCand.RaffleCost, raffleCand.RaffleProgress + gain);
                Dirty(uid, raffleCand);
            }

            if (comp.Points < comp.Max || roundDuration < _evolutionAccumulatePointsBefore)
            {
                if (lacksGranter)
                    continue;

                SetPoints((uid, comp), comp.Points + gain);
            }
            else if (comp.Points > comp.Max)
            {
                SetPoints((uid, comp), FixedPoint2.Max(comp.Points - gain, comp.Max));
            }
        }

        if (time < _nextRaffleResolve)
            return;

        _nextRaffleResolve = time + _raffleResolveInterval;
        ResolveRaffles();
    }
}

public readonly record struct XenoTierReservation(EntProtoId Target, int Tier, int FromTier);
